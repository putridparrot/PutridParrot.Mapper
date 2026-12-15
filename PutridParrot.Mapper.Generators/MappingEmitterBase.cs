using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace PutridParrot.Mapper.Generators;

/// <summary>
/// Type analysis and value conversion shared by the [Mapper] attribute front end (MapperEmitter)
/// and the AutoMapper-style Profile front end (ProfileMapEmitter, in PutridParrot.Mapper.Profiles.Generators). Derived classes supply the
/// behaviour that differs between them through the protected virtual hooks.
/// </summary>
internal abstract class MappingEmitterBase
{
    protected const string Linq = "global::System.Linq.Enumerable";

    protected static readonly SymbolDisplayFormat TypeFormat = SymbolDisplayFormat.FullyQualifiedFormat
        .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    protected static readonly string GeneratedCodeAttribute =
        $"[global::System.CodeDom.Compiler.GeneratedCode(\"{typeof(MappingEmitterBase).Assembly.GetName().Name}\", \"{typeof(MappingEmitterBase).Assembly.GetName().Version}\")]";

    private readonly ISymbol _accessibleWithin;
    private readonly List<DiagnosticInfo> _diagnostics = new();
    private readonly HashSet<DiagnosticInfo> _reported = new();
    private readonly Dictionary<ITypeSymbol, Dictionary<string, SourceMember>> _sourceMemberCache = new(SymbolEqualityComparer.Default);
    private readonly INamedTypeSymbol? _list;
    private readonly INamedTypeSymbol? _hashSet;
    private readonly INamedTypeSymbol? _iSet;
    private readonly INamedTypeSymbol? _iReadOnlySet;
    private readonly INamedTypeSymbol? _dictionary;
    private readonly INamedTypeSymbol? _iDictionary;
    private readonly INamedTypeSymbol? _iReadOnlyDictionary;
    private readonly INamedTypeSymbol? _keyValuePair;

    /// <param name="accessibleWithin">Where the generated code lives, for member accessibility checks.</param>
    protected MappingEmitterBase(CSharpCompilation compilation, ISymbol accessibleWithin, CancellationToken cancellationToken)
    {
        Compilation = compilation;
        CancellationToken = cancellationToken;
        _accessibleWithin = accessibleWithin;

        _list = compilation.GetTypeByMetadataName("System.Collections.Generic.List`1");
        _hashSet = compilation.GetTypeByMetadataName("System.Collections.Generic.HashSet`1");
        _iSet = compilation.GetTypeByMetadataName("System.Collections.Generic.ISet`1");
        _iReadOnlySet = compilation.GetTypeByMetadataName("System.Collections.Generic.IReadOnlySet`1");
        _dictionary = compilation.GetTypeByMetadataName("System.Collections.Generic.Dictionary`2");
        _iDictionary = compilation.GetTypeByMetadataName("System.Collections.Generic.IDictionary`2");
        _iReadOnlyDictionary = compilation.GetTypeByMetadataName("System.Collections.Generic.IReadOnlyDictionary`2");
        _keyValuePair = compilation.GetTypeByMetadataName("System.Collections.Generic.KeyValuePair`2");
    }

    protected CSharpCompilation Compilation { get; }

    protected CancellationToken CancellationToken { get; }

    /// <summary>
    /// The declared mapping currently being generated; diagnostics raised while generating it
    /// (or the nested methods it causes) are reported here.
    /// </summary>
    protected Location? Origin { get; set; }

    protected EquatableArray<DiagnosticInfo> ReportedDiagnostics => new(_diagnostics.ToArray());

    // ---- Hooks ------------------------------------------------------------------------------------

    /// <summary>Step 1 of <see cref="Convert"/>: a user-supplied method for exactly these types.</summary>
    protected virtual string? ConvertWithMethod(string expression, ITypeSymbol source, ITypeSymbol target, bool isStatic, bool notNull) => null;

    /// <summary>Nested objects of different types.</summary>
    protected abstract string? ConvertComplex(string expression, ITypeSymbol source, ITypeSymbol target, bool isStatic, bool notNull);

    /// <summary>Nested objects of the same type.</summary>
    protected virtual string ConvertSameComplex(string expression, ITypeSymbol type, bool notNull) => expression;

    /// <summary>Last resort when no other conversion applies.</summary>
    protected virtual string? ConvertFallback(string expression, ITypeSymbol source, ITypeSymbol target, bool notNull) => null;

    /// <summary>When true a null source collection maps to an empty collection rather than null.</summary>
    protected virtual bool NullCollectionsAsEmpty => false;

    /// <summary>When true an enum value without a same-named target member is cast by value instead of throwing.</summary>
    protected virtual bool EnumFallbackByValue => false;

    /// <summary>When true strings convert to enum members whatever their case.</summary>
    protected virtual bool EnumParseIgnoresCase => false;

    // ---- Conversion -------------------------------------------------------------------------------

    /// <summary>
    /// Returns a C# expression converting <paramref name="expression"/> from <paramref name="source"/>
    /// to <paramref name="target"/>, or null if no conversion exists.
    /// </summary>
    /// <param name="notNull">True when the caller has already established the expression is non-null.</param>
    protected string? Convert(string expression, ITypeSymbol source, ITypeSymbol target, bool isStatic, int depth, bool notNull = false)
    {
        CancellationToken.ThrowIfCancellationRequested();

        // 1. A user method for exactly these types always wins
        var custom = ConvertWithMethod(expression, source, target, isStatic, notNull);
        if (custom is not null)
            return custom;

        // 2. Nullable<T> on either side
        var sourceUnderlying = NullableUnderlying(source);
        var targetUnderlying = NullableUnderlying(target);
        if (sourceUnderlying is not null || targetUnderlying is not null)
        {
            if (Same(source, target))
                return expression;

            if (sourceUnderlying is not null && targetUnderlying is not null)
            {
                var inner = Convert($"{expression}.Value", sourceUnderlying, targetUnderlying, isStatic, depth, notNull: true);
                return inner is null ? null : $"({expression}.HasValue ? ({Code(target)})({inner}) : null)";
            }

            if (sourceUnderlying is not null)
                return Convert($"{expression}.GetValueOrDefault()", sourceUnderlying, target, isStatic, depth, notNull: true);

            var converted = Convert(expression, source, targetUnderlying!, isStatic, depth, notNull: true);
            if (converted is null)
                return null;

            return source.IsReferenceType && !notNull
                ? $"({expression} is null ? null : ({Code(target)})({converted}))"
                : $"({Code(target)})({converted})";
        }

        // 3. Collections - including same-typed ones, so source and target never share an instance
        if (TryConvertCollection(expression, source, target, isStatic, depth, notNull, out var collection))
            return collection;

        if (Same(source, target))
            return IsComplex(source) ? ConvertSameComplex(expression, source, notNull) : expression;

        // 4. Enums
        if (source.TypeKind == TypeKind.Enum && target.TypeKind == TypeKind.Enum)
            return ConvertEnum(expression, (INamedTypeSymbol)source, (INamedTypeSymbol)target);

        if (source.TypeKind == TypeKind.Enum && target.SpecialType == SpecialType.System_String)
            return $"{expression}.ToString()";

        if (source.SpecialType == SpecialType.System_String && target.TypeKind == TypeKind.Enum)
            return GuardNull(expression, source, ParseEnum(expression, target), notNull);

        // 5. Anything the language converts implicitly (numeric widening, derived -> base, implicit operators)
        if (Compilation.ClassifyConversion(source, target).IsImplicit)
            return expression;

        // 6. Nested objects
        if (IsComplex(source) && IsComplex(target))
            return ConvertComplex(expression, source, target, isStatic, notNull);

        return ConvertFallback(expression, source, target, notNull);
    }

    private bool TryConvertCollection(string expression, ITypeSymbol source, ITypeSymbol target, bool isStatic, int depth, bool notNull, out string? result)
    {
        result = null;

        if (source.SpecialType == SpecialType.System_String || target.SpecialType == SpecialType.System_String)
            return false;

        if (target is INamedTypeSymbol { IsGenericType: true } targetNamed && IsDictionary(targetNamed))
        {
            if (GetEnumerableElementType(source) is not INamedTypeSymbol { IsGenericType: true } pair || !Same(pair.OriginalDefinition, _keyValuePair))
                return false;

            var kv = $"kv{depth}";
            var targetKey = targetNamed.TypeArguments[0];
            var targetValue = targetNamed.TypeArguments[1];
            var key = Convert($"{kv}.Key", pair.TypeArguments[0], targetKey, isStatic, depth + 1);
            var value = Convert($"{kv}.Value", pair.TypeArguments[1], targetValue, isStatic, depth + 1);
            if (key is not null && value is not null)
            {
                result = GuardNullCollection(expression, source,
                    $"{Linq}.ToDictionary<{Code(pair)}, {Code(targetKey)}, {Code(targetValue)}>({expression}, {kv} => {key}, {kv} => {value})",
                    $"new global::System.Collections.Generic.Dictionary<{Code(targetKey)}, {Code(targetValue)}>()",
                    notNull);
            }
            return true;
        }

        var targetElement = GetCollectionElementType(target, out var kind);
        var sourceElement = targetElement is null ? null : GetEnumerableElementType(source);
        if (targetElement is null || sourceElement is null)
            return false;

        var item = $"item{depth}";
        var element = Convert(item, sourceElement, targetElement, isStatic, depth + 1);
        if (element is null)
            return true;

        var sequence = element == item && Same(sourceElement, targetElement)
            ? expression
            : $"{Linq}.Select<{Code(sourceElement)}, {Code(targetElement)}>({expression}, {item} => {element})";

        var elementCode = Code(targetElement);
        var (created, empty) = kind switch
        {
            CollectionKind.Array => ($"{Linq}.ToArray({sequence})", $"global::System.Array.Empty<{elementCode}>()"),
            CollectionKind.Set => ($"new global::System.Collections.Generic.HashSet<{elementCode}>({sequence})", $"new global::System.Collections.Generic.HashSet<{elementCode}>()"),
            _ => ($"{Linq}.ToList({sequence})", $"new global::System.Collections.Generic.List<{elementCode}>()"),
        };

        result = GuardNullCollection(expression, source, created, empty, notNull);
        return true;
    }

    protected string ParseEnum(string expression, ITypeSymbol target)
    {
        // Members that differ only by case need an exact match to tell them apart
        var names = target.GetMembers().OfType<IFieldSymbol>().Where(f => f.HasConstantValue).Select(f => f.Name).ToList();
        var ignoreCase = EnumParseIgnoresCase && names.Distinct(StringComparer.OrdinalIgnoreCase).Count() == names.Count;

        return $"({Code(target)})global::System.Enum.Parse(typeof({Code(target)}), {expression}{(ignoreCase ? ", true" : "")})";
    }

    private string ConvertEnum(string expression, INamedTypeSymbol source, INamedTypeSymbol target)
    {
        // Flags combine values, so name matching doesn't apply
        if (source.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "System.FlagsAttribute"))
            return $"({Code(target)})({expression})";

        var targetNames = new HashSet<string>(target.GetMembers().OfType<IFieldSymbol>().Where(f => f.HasConstantValue).Select(f => f.Name));
        var seenValues = new HashSet<object?>();
        var arms = new List<string>();

        foreach (var field in source.GetMembers().OfType<IFieldSymbol>().Where(f => f.HasConstantValue))
        {
            if (!targetNames.Contains(field.Name))
            {
                if (!EnumFallbackByValue)
                    Report(Diagnostics.UnmatchedEnumMember, Origin, Display(source), field.Name, Display(target));
                continue;
            }

            // Aliased values (two names, one value) would make duplicate switch arms
            if (seenValues.Add(field.ConstantValue))
                arms.Add($"{Code(source)}.{Identifier(field.Name)} => {Code(target)}.{Identifier(field.Name)}");
        }

        arms.Add(EnumFallbackByValue
            ? $"_ => ({Code(target)})({expression})"
            : $"_ => throw new global::System.ArgumentOutOfRangeException(null, {expression}, \"Value has no matching member in {Display(target)}\")");
        return $"({expression} switch {{ {string.Join(", ", arms)} }})";
    }

    protected static string GuardNull(string expression, ITypeSymbol source, string conversion, bool notNull) =>
        !source.IsReferenceType || notNull
            ? conversion
            : $"({expression} is null ? default : {conversion})";

    private string GuardNullCollection(string expression, ITypeSymbol source, string conversion, string empty, bool notNull) =>
        !source.IsReferenceType || notNull
            ? conversion
            : $"({expression} is null ? {(NullCollectionsAsEmpty ? empty : "default")} : {conversion})";

    // ---- Projection (expression trees for queries) --------------------------------------------------

    /// <summary>Why the last <see cref="Project"/> call returned null, when there's something more specific to say.</summary>
    protected string? ProjectionFailure { get; set; }

    /// <summary>A user-supplied conversion for exactly these types. Returns true with a null result when it can't be translated.</summary>
    protected virtual bool TryProjectWithMethod(string expression, ITypeSymbol source, ITypeSymbol target, int depth, out string? result)
    {
        result = null;
        return false;
    }

    /// <summary>Nested objects.</summary>
    protected abstract string? ProjectComplex(string expression, ITypeSymbol source, ITypeSymbol target, int depth);

    /// <summary>Last resort when no other conversion applies.</summary>
    protected virtual string? ProjectFallback(string expression, ITypeSymbol source, ITypeSymbol target) => null;

    /// <summary>The query-friendly counterpart of <see cref="Convert"/>.</summary>
    protected string? Project(string expression, ITypeSymbol source, ITypeSymbol target, int depth)
    {
        CancellationToken.ThrowIfCancellationRequested();

        if (TryProjectWithMethod(expression, source, target, depth, out var custom))
            return custom;

        if (Same(source, target))
            return expression;

        var sourceUnderlying = NullableUnderlying(source);
        var targetUnderlying = NullableUnderlying(target);
        if (sourceUnderlying is not null || targetUnderlying is not null)
        {
            if (sourceUnderlying is not null && targetUnderlying is not null)
            {
                var inner = Project($"{expression}.Value", sourceUnderlying, targetUnderlying, depth);
                return inner is null ? null : $"({expression} == null ? ({Code(target)})null : ({Code(target)})({inner}))";
            }

            if (sourceUnderlying is not null)
                return Project($"({expression} ?? default({Code(sourceUnderlying)}))", sourceUnderlying, target, depth);

            var converted = Project(expression, source, targetUnderlying!, depth);
            return converted is null ? null : $"({Code(target)})({converted})";
        }

        if (source.SpecialType != SpecialType.System_String && target.SpecialType != SpecialType.System_String)
        {
            if (target is INamedTypeSymbol named && IsDictionary(named))
                return null;

            var targetElement = GetCollectionElementType(target, out var kind);
            var sourceElement = targetElement is null ? null : GetEnumerableElementType(source);
            if (targetElement is not null && sourceElement is not null)
            {
                var item = $"item{depth}";
                var element = Project(item, sourceElement, targetElement, depth + 1);
                if (element is null)
                    return null;

                var sequence = element == item && Same(sourceElement, targetElement)
                    ? expression
                    : $"{Linq}.Select<{Code(sourceElement)}, {Code(targetElement)}>({expression}, {item} => {element})";

                return kind switch
                {
                    CollectionKind.Array => $"{Linq}.ToArray({sequence})",
                    CollectionKind.Set => $"new global::System.Collections.Generic.HashSet<{Code(targetElement)}>({sequence})",
                    _ => $"{Linq}.ToList({sequence})",
                };
            }
        }

        if (source.TypeKind == TypeKind.Enum && target.TypeKind == TypeKind.Enum)
            return ProjectEnum(expression, (INamedTypeSymbol)source, (INamedTypeSymbol)target);

        if (source.TypeKind == TypeKind.Enum && target.SpecialType == SpecialType.System_String)
            return $"{expression}.ToString()";

        if (source.SpecialType == SpecialType.System_String && target.TypeKind == TypeKind.Enum)
            return ParseEnum(expression, target);

        if (Compilation.ClassifyConversion(source, target).IsImplicit)
            return expression;

        return IsComplex(source)
            ? ProjectComplex(expression, source, target, depth)
            : ProjectFallback(expression, source, target);
    }

    /// <summary>Enum to enum by name, falling back to the value, as nested conditionals (no switch in expression trees).</summary>
    private string? ProjectEnum(string expression, INamedTypeSymbol source, INamedTypeSymbol target)
    {
        var fallback = $"({Code(target)})({expression})";
        if (source.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "System.FlagsAttribute"))
            return fallback;

        var targetNames = new HashSet<string>(target.GetMembers().OfType<IFieldSymbol>().Where(f => f.HasConstantValue).Select(f => f.Name));

        // An expression tree can't throw for a value without a counterpart
        if (!EnumFallbackByValue && source.GetMembers().OfType<IFieldSymbol>().FirstOrDefault(f => f.HasConstantValue && !targetNames.Contains(f.Name)) is { } unmatched)
        {
            ProjectionFailure = $"'{Display(source)}.{unmatched.Name}' has no member with the same name in '{Display(target)}'";
            return null;
        }

        var arms = source.GetMembers().OfType<IFieldSymbol>()
            .Where(f => f.HasConstantValue && targetNames.Contains(f.Name))
            .Select(f => $"{expression} == {Code(source)}.{Identifier(f.Name)} ? {Code(target)}.{Identifier(f.Name)} : ");

        return $"({string.Concat(arms)}{fallback})";
    }

    protected static string DefaultValue(IParameterSymbol parameter)
    {
        var type = Code(parameter.Type);
        if (!parameter.HasExplicitDefaultValue || parameter.ExplicitDefaultValue is null)
            return $"default({type})";

        return $"({type})({SymbolDisplay.FormatPrimitive(parameter.ExplicitDefaultValue, quoteStrings: true, useHexadecimalNumbers: false)})";
    }

    /// <summary>
    /// The compiler builds object initializers in expression trees with Expression.Bind(MethodInfo), which the
    /// trimmer warns about because it needs the property's metadata. Keep that metadata, then suppress the warning.
    /// The attributes don't exist before .NET 5, where there's no trimming either.
    /// </summary>
    protected void WriteTrimmingAttributes(CodeWriter writer, params ITypeSymbol[] targets)
    {
        const string ns = "System.Diagnostics.CodeAnalysis";
        foreach (var name in new[] { "DynamicDependencyAttribute", "DynamicallyAccessedMemberTypes", "UnconditionalSuppressMessageAttribute" })
        {
            if (Compilation.GetTypeByMetadataName($"{ns}.{name}") is not { } type || !IsAccessible(type))
                return;
        }

        var members = $"global::{ns}.DynamicallyAccessedMemberTypes";
        foreach (var target in targets)
            writer.Line($"[global::{ns}.DynamicDependency({members}.PublicProperties | {members}.NonPublicProperties, typeof({Code(NotAnnotated(target))}))]");
        writer.Line($"[global::{ns}.UnconditionalSuppressMessage(\"Trimming\", \"IL2026\", Justification = \"DynamicDependency keeps the bound properties\")]");
    }

    // ---- Members ----------------------------------------------------------------------------------

    protected List<SourceMember>? ResolvePath(ITypeSymbol type, string path) =>
        ResolvePath(type, path.Split('.').Select(p => p.Trim()));

    protected List<SourceMember>? ResolvePath(ITypeSymbol type, IEnumerable<string> names)
    {
        var result = new List<SourceMember>();
        var current = type;

        foreach (var name in names)
        {
            if (!GetSourceMembers(current).TryGetValue(name, out var member))
                return null;

            result.Add(member);
            current = member.Type;
        }

        return result;
    }

    /// <summary>
    /// Finds a source member path whose names concatenate to <paramref name="targetName"/>
    /// (AddressStreet -> Address.Street), preferring the longest prefix at each level.
    /// </summary>
    protected List<SourceMember>? TryFlatten(Dictionary<string, SourceMember> sourceMembers, string targetName, StringComparison comparison)
    {
        foreach (var member in sourceMembers.Values.OrderByDescending(m => m.Name.Length))
        {
            // Any non-primitive member can be flattened through, including collections (OrdersCount -> Orders.Count)
            if (targetName.Length <= member.Name.Length
                || !targetName.StartsWith(member.Name, comparison)
                || member.Type is not (INamedTypeSymbol { SpecialType: SpecialType.None } or IArrayTypeSymbol))
            {
                continue;
            }

            var rest = targetName.Substring(member.Name.Length);
            var innerMembers = GetSourceMembers(member.Type);
            var inner = FindMember(innerMembers, rest, comparison);
            var path = inner is not null ? new List<SourceMember> { inner } : TryFlatten(innerMembers, rest, comparison);

            if (path is not null)
            {
                path.Insert(0, member);
                return path;
            }
        }

        return null;
    }

    protected static SourceMember? FindMember(Dictionary<string, SourceMember> members, string name, StringComparison comparison)
    {
        if (members.TryGetValue(name, out var member))
            return member;

        return comparison == StringComparison.Ordinal
            ? null
            : members.Values.FirstOrDefault(m => string.Equals(m.Name, name, comparison));
    }

    protected Dictionary<string, SourceMember> GetSourceMembers(ITypeSymbol type)
    {
        if (_sourceMemberCache.TryGetValue(type, out var cached))
            return cached;

        var members = new Dictionary<string, SourceMember>(StringComparer.Ordinal);
        var types = type.TypeKind == TypeKind.Interface
            ? new[] { type }.Concat(type.AllInterfaces)
            : TypeAndBaseTypes(type);

        foreach (var declaringType in types)
        {
            foreach (var member in declaringType.GetMembers())
            {
                if (member.IsStatic || members.ContainsKey(member.Name))
                    continue;

                switch (member)
                {
                    case IPropertySymbol { IsIndexer: false, GetMethod: { } getter } property when IsAccessible(getter):
                        members[property.Name] = new SourceMember(property.Name, property.Type, declaringType);
                        break;
                    case IFieldSymbol { IsImplicitlyDeclared: false } field when IsAccessible(field):
                        members[field.Name] = new SourceMember(field.Name, field.Type, declaringType);
                        break;
                }
            }
        }

        _sourceMemberCache[type] = members;
        return members;
    }

    protected List<TargetMember> GetTargetMembers(ITypeSymbol type)
    {
        var members = new List<TargetMember>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        // Base type members first, so generated assignments follow declaration order
        foreach (var declaringType in TypeAndBaseTypes(type).Reverse())
        {
            foreach (var member in declaringType.GetMembers())
            {
                if (member.IsStatic)
                    continue;

                switch (member)
                {
                    case IPropertySymbol { IsIndexer: false, SetMethod: { } setter } property when IsAccessible(setter) && seen.Add(property.Name):
                        members.Add(new TargetMember(property.Name, property.Type, setter.IsInitOnly || property.IsRequired, setter.IsInitOnly));
                        break;
                    case IFieldSymbol { IsImplicitlyDeclared: false, IsReadOnly: false, IsConst: false } field when IsAccessible(field) && seen.Add(field.Name):
                        members.Add(new TargetMember(field.Name, field.Type, field.IsRequired, InitOnly: false));
                        break;
                }
            }
        }

        return members;
    }

    /// <summary>
    /// A parameterless constructor if there is one, otherwise the widest constructor (e.g. a positional
    /// record's) whose parameters can all be satisfied.
    /// </summary>
    protected static IMethodSymbol? SelectConstructor(List<IMethodSymbol> constructors, Func<IParameterSymbol, bool> canSupply)
    {
        var parameterless = constructors.FirstOrDefault(c => c.Parameters.Length == 0);
        if (parameterless is not null)
            return parameterless;

        return constructors
            .OrderByDescending(c => c.Parameters.Length)
            .FirstOrDefault(c => c.Parameters.All(p => p.HasExplicitDefaultValue || canSupply(p)));
    }

    protected List<IMethodSymbol> GetConstructors(INamedTypeSymbol type) =>
        type.InstanceConstructors.Where(c => IsAccessible(c) && !IsCopyConstructor(c, type)).ToList();

    // ---- Type helpers -----------------------------------------------------------------------------

    protected static IEnumerable<ITypeSymbol> TypeAndBaseTypes(ITypeSymbol type)
    {
        for (ITypeSymbol? current = type;
             current is not null && current.SpecialType is not (SpecialType.System_Object or SpecialType.System_ValueType);
             current = current.BaseType)
        {
            yield return current;
        }
    }

    protected static ITypeSymbol? GetEnumerableElementType(ITypeSymbol type)
    {
        if (type is IArrayTypeSymbol array)
            return array.ElementType;

        if (type is INamedTypeSymbol named && named.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T)
            return named.TypeArguments[0];

        return type.AllInterfaces
            .FirstOrDefault(i => i.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T)
            ?.TypeArguments[0];
    }

    protected ITypeSymbol? GetCollectionElementType(ITypeSymbol type, out CollectionKind kind)
    {
        kind = CollectionKind.List;

        if (type is IArrayTypeSymbol { Rank: 1 } array)
        {
            kind = CollectionKind.Array;
            return array.ElementType;
        }

        if (type is not INamedTypeSymbol { IsGenericType: true, TypeArguments.Length: 1 } named)
            return null;

        var definition = named.OriginalDefinition;
        switch (definition.SpecialType)
        {
            case SpecialType.System_Collections_Generic_IEnumerable_T:
            case SpecialType.System_Collections_Generic_IList_T:
            case SpecialType.System_Collections_Generic_ICollection_T:
            case SpecialType.System_Collections_Generic_IReadOnlyList_T:
            case SpecialType.System_Collections_Generic_IReadOnlyCollection_T:
                return named.TypeArguments[0];
        }

        if (Same(definition, _list))
            return named.TypeArguments[0];

        if (Same(definition, _hashSet) || Same(definition, _iSet) || Same(definition, _iReadOnlySet))
        {
            kind = CollectionKind.Set;
            return named.TypeArguments[0];
        }

        return null;
    }

    protected bool IsDictionary(INamedTypeSymbol type)
    {
        var definition = type.OriginalDefinition;
        return Same(definition, _dictionary) || Same(definition, _iDictionary) || Same(definition, _iReadOnlyDictionary);
    }

    /// <summary>
    /// A user-defined class/struct whose members can be mapped one by one. Framework types
    /// (System.*) and collections are excluded so they never get member-wise mapped by accident.
    /// </summary>
    protected static bool IsComplex(ITypeSymbol type)
    {
        if (type is not INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Struct or TypeKind.Interface, SpecialType: SpecialType.None } named)
            return false;

        var ns = named.ContainingNamespace?.ToDisplayString() ?? "";
        if (ns == "System" || ns.StartsWith("System.", StringComparison.Ordinal))
            return false;

        return !named.AllInterfaces.Any(i => i.SpecialType == SpecialType.System_Collections_IEnumerable);
    }

    protected static ITypeSymbol? NullableUnderlying(ITypeSymbol type) =>
        type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
            ? nullable.TypeArguments[0]
            : null;

    protected static bool IsCopyConstructor(IMethodSymbol constructor, INamedTypeSymbol type) =>
        constructor.Parameters.Length == 1 && Same(constructor.Parameters[0].Type, type);

    protected bool IsAccessible(ISymbol symbol) => Compilation.IsSymbolAccessibleWithin(symbol, _accessibleWithin);

    protected static bool Same(ITypeSymbol? a, ITypeSymbol? b) => SymbolEqualityComparer.Default.Equals(a, b);

    protected static ITypeSymbol NotAnnotated(ITypeSymbol type) =>
        type.IsReferenceType ? type.WithNullableAnnotation(NullableAnnotation.NotAnnotated) : type;

    protected static string Code(ITypeSymbol type) => type.ToDisplayString(TypeFormat);

    protected static string Display(ITypeSymbol type) => type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);

    protected static string Key(ITypeSymbol type) => type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

    protected static string Identifier(string name) =>
        SyntaxFacts.IsReservedKeyword(SyntaxFacts.GetKeywordKind(name)) ? "@" + name : name;

    protected void Report(DiagnosticDescriptor descriptor, Location? location, params string[] args)
    {
        var diagnostic = DiagnosticInfo.Create(descriptor, location, args);
        if (_reported.Add(diagnostic))
            _diagnostics.Add(diagnostic);
    }

    protected enum CollectionKind
    {
        List,
        Array,
        Set,
    }

    protected sealed record SourceMember(string Name, ITypeSymbol Type, ITypeSymbol Owner);

    /// <param name="InitializerOnly">init-only or required, so it can only be set in an object initializer.</param>
    /// <param name="InitOnly">init-only, so it can't be set on an existing object either.</param>
    protected sealed record TargetMember(string Name, ITypeSymbol Type, bool InitializerOnly, bool InitOnly);
}
