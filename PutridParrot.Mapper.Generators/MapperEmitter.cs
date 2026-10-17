using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace PutridParrot.Mapper.Generators;

/// <summary>
/// Builds the generated source for a single [Mapper] class.
/// </summary>
/// <remarks>
/// Each partial mapping method gets a body of the form <c>return new Target(ctorArgs) { Member = conversion, ... };</c>.
/// Member conversions are resolved in priority order (see <see cref="Convert"/>), and nested object graphs
/// that have no explicit mapping method get a private generated method of their own.
/// </remarks>
internal sealed class MapperEmitter
{
    private const string MapPropertyAttributeName = "PutridParrot.Mapper.MapPropertyAttribute";
    private const string IgnoreTargetAttributeName = "PutridParrot.Mapper.MapperIgnoreTargetAttribute";
    private const string Linq = "global::System.Linq.Enumerable";

    private static readonly SymbolDisplayFormat TypeFormat = SymbolDisplayFormat.FullyQualifiedFormat
        .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    private static readonly string GeneratedCodeAttribute =
        $"[global::System.CodeDom.Compiler.GeneratedCode(\"PutridParrot.Mapper.Generators\", \"{typeof(MapperEmitter).Assembly.GetName().Version}\")]";

    private readonly INamedTypeSymbol _mapper;
    private readonly CSharpCompilation _compilation;
    private readonly CancellationToken _cancellationToken;
    private readonly CodeWriter _writer = new();
    private readonly List<DiagnosticInfo> _diagnostics = new();
    private readonly HashSet<DiagnosticInfo> _reported = new();
    private readonly List<IMethodSymbol> _converters = new();
    private readonly Dictionary<string, AutoMethod> _autoMethods = new(StringComparer.Ordinal);
    private readonly Queue<AutoMethod> _pending = new();
    private readonly HashSet<string> _usedNames;
    private readonly INamedTypeSymbol? _list;
    private readonly INamedTypeSymbol? _hashSet;
    private readonly INamedTypeSymbol? _iSet;
    private readonly INamedTypeSymbol? _iReadOnlySet;
    private readonly INamedTypeSymbol? _dictionary;
    private readonly INamedTypeSymbol? _iDictionary;
    private readonly INamedTypeSymbol? _iReadOnlyDictionary;
    private readonly INamedTypeSymbol? _keyValuePair;
    private bool _allConvertersStatic;
    private bool _firstMethod = true;

    // The declared mapping method currently being generated; diagnostics raised while
    // generating it (or the nested methods it causes) are reported here.
    private Location? _origin;

    private MapperEmitter(INamedTypeSymbol mapper, CSharpCompilation compilation, CancellationToken cancellationToken)
    {
        _mapper = mapper;
        _compilation = compilation;
        _cancellationToken = cancellationToken;
        _usedNames = new HashSet<string>(mapper.MemberNames, StringComparer.Ordinal);

        _list = compilation.GetTypeByMetadataName("System.Collections.Generic.List`1");
        _hashSet = compilation.GetTypeByMetadataName("System.Collections.Generic.HashSet`1");
        _iSet = compilation.GetTypeByMetadataName("System.Collections.Generic.ISet`1");
        _iReadOnlySet = compilation.GetTypeByMetadataName("System.Collections.Generic.IReadOnlySet`1");
        _dictionary = compilation.GetTypeByMetadataName("System.Collections.Generic.Dictionary`2");
        _iDictionary = compilation.GetTypeByMetadataName("System.Collections.Generic.IDictionary`2");
        _iReadOnlyDictionary = compilation.GetTypeByMetadataName("System.Collections.Generic.IReadOnlyDictionary`2");
        _keyValuePair = compilation.GetTypeByMetadataName("System.Collections.Generic.KeyValuePair`2");
    }

    public static MapperResult Emit(INamedTypeSymbol mapper, Compilation compilation, CancellationToken cancellationToken) =>
        new MapperEmitter(mapper, (CSharpCompilation)compilation, cancellationToken).Run();

    private MapperResult Run()
    {
        var hintName = _mapper.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat).Replace("global::", "") + ".g.cs";

        for (var type = _mapper; type is not null; type = type.ContainingType)
        {
            if (type.IsGenericType)
            {
                Report(Diagnostics.GenericMapperNotSupported, _mapper.Locations.FirstOrDefault(), _mapper.Name);
                return Result(hintName, null);
            }

            if (!IsPartial(type))
            {
                Report(Diagnostics.MapperMustBePartial, type.Locations.FirstOrDefault(), type.Name);
                return Result(hintName, null);
            }
        }

        var toGenerate = CollectMethods();
        if (toGenerate.Count == 0)
            return Result(hintName, null);

        _allConvertersStatic = _converters.All(c => c.IsStatic);

        var containingTypes = new List<INamedTypeSymbol>();
        for (var type = _mapper; type is not null; type = type.ContainingType)
            containingTypes.Insert(0, type);

        _writer.Line("// <auto-generated/>");
        _writer.Line("#nullable enable annotations");
        _writer.Line();

        var ns = _mapper.ContainingNamespace;
        if (!ns.IsGlobalNamespace)
        {
            _writer.Line($"namespace {ns.ToDisplayString()}");
            _writer.Open();
        }

        foreach (var type in containingTypes)
        {
            _writer.Line($"{(type.IsStatic ? "static " : "")}partial {TypeKeyword(type)} {Identifier(type.Name)}");
            _writer.Open();
        }

        foreach (var method in toGenerate)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            WriteDeclaredMethod(method);
        }

        while (_pending.Count > 0)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            WriteAutoMethod(_pending.Dequeue());
        }

        foreach (var _ in containingTypes)
            _writer.Close();

        if (!ns.IsGlobalNamespace)
            _writer.Close();

        return Result(hintName, _writer.ToString());
    }

    private List<IMethodSymbol> CollectMethods()
    {
        var toGenerate = new List<IMethodSymbol>();

        foreach (var member in _mapper.GetMembers())
        {
            if (member is not IMethodSymbol { MethodKind: MethodKind.Ordinary } method)
                continue;

            var isMappingShape = method.Parameters.Length == 1
                                 && method.Parameters[0].RefKind == RefKind.None
                                 && !method.ReturnsVoid
                                 && method.RefKind == RefKind.None
                                 && !method.IsGenericMethod;

            if (method.IsPartialDefinition && method.PartialImplementationPart is null)
            {
                if (isMappingShape)
                {
                    toGenerate.Add(method);
                }
                else if (!(method.ReturnsVoid && method.DeclaredAccessibility == Accessibility.Private))
                {
                    // An implicitly private void partial is an optional hook, not a mapping method
                    Report(Diagnostics.InvalidSignature, method.Locations.FirstOrDefault(), method.Name);
                    continue;
                }
            }

            // Every single-argument method on the mapper (declared mappings and hand-written
            // methods alike) is used to convert members of matching types
            if (isMappingShape)
                _converters.Add(method);
        }

        return toGenerate;
    }

    private void WriteDeclaredMethod(IMethodSymbol method)
    {
        _origin = method.Locations.FirstOrDefault();

        var parameter = method.Parameters[0];
        var parameterName = Identifier(parameter.Name);

        var modifiers = AccessibilityKeyword(method.DeclaredAccessibility)
                        + (method.IsStatic ? "static " : "")
                        + (method.IsVirtual ? "virtual " : "")
                        + (method.IsOverride ? "override " : "")
                        + (method.IsSealed ? "sealed " : "");

        BeginMethod();
        _writer.Line($"{modifiers}partial {Code(method.ReturnType)} {Identifier(method.Name)}({Code(parameter.Type)} {parameterName})");
        _writer.Open();

        if (parameter.Type.IsReferenceType)
        {
            _writer.Line(parameter.NullableAnnotation == NullableAnnotation.Annotated
                ? $"if ({parameterName} is null) return default;"
                : $"if ({parameterName} is null) throw new global::System.ArgumentNullException(nameof({parameterName}));");
        }

        WriteMappingBody(parameter.Type, method.ReturnType, parameterName, ReadConfig(method), method.IsStatic);
        _writer.Close();
    }

    private void WriteAutoMethod(AutoMethod method)
    {
        _origin = method.Origin;

        BeginMethod();
        _writer.Line($"private {(method.IsStatic ? "static " : "")}{Code(NotAnnotated(method.Target))} {method.Name}({Code(NotAnnotated(method.Source))} source)");
        _writer.Open();
        WriteMappingBody(method.Source, method.Target, "source", MappingConfig.Empty, method.IsStatic);
        _writer.Close();
    }

    private void BeginMethod()
    {
        if (!_firstMethod)
            _writer.Line();
        _firstMethod = false;
        _writer.Line(GeneratedCodeAttribute);
    }

    private void WriteMappingBody(ITypeSymbol source, ITypeSymbol target, string parameterName, MappingConfig config, bool isStatic)
    {
        var sourceMembers = GetSourceMembers(source);
        var targetMembers = GetTargetMembers(target);

        if (target is not INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Struct, IsAbstract: false } targetType)
        {
            Report(Diagnostics.NoUsableConstructor, _origin, Display(target), Display(source));
            _writer.Line("throw new global::System.NotSupportedException();");
            return;
        }

        var constructors = targetType.InstanceConstructors
            .Where(c => IsAccessible(c) && !IsCopyConstructor(c, targetType))
            .ToList();

        ValidateConfig(config, source, target, sourceMembers, targetMembers, constructors);

        var constructor = SelectConstructor(constructors, sourceMembers, config);
        if (constructor is null)
        {
            Report(Diagnostics.NoUsableConstructor, _origin, Display(target), Display(source));
            _writer.Line("throw new global::System.NotSupportedException();");
            return;
        }

        var arguments = new List<string>();
        var constructorParameters = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var parameter in constructor.Parameters)
        {
            constructorParameters.Add(parameter.Name);

            // A null source here means an optional parameter, left at its default
            var sourceMember = ResolveSource(parameter.Name, sourceMembers, config, ignoreCase: true);
            if (sourceMember is null)
                continue;

            var value = ConvertMember(parameterName, sourceMember, parameter.Type, target, parameter.Name, isStatic);
            if (value is not null)
                arguments.Add($"{Identifier(parameter.Name)}: {value}");
        }

        var assignments = new List<string>();
        foreach (var member in targetMembers)
        {
            if (constructorParameters.Contains(member.Name) || config.IsIgnored(member.Name))
                continue;

            var sourceMember = ResolveSource(member.Name, sourceMembers, config, ignoreCase: false);
            if (sourceMember is null)
            {
                // An explicit mapping to a missing source has already been reported as PPM004
                if (config.FindSource(member.Name, ignoreCase: false) is null)
                    Report(Diagnostics.UnmappedTargetMember, _origin, Display(target), member.Name, Display(source));
                continue;
            }

            var value = ConvertMember(parameterName, sourceMember, member.Type, target, member.Name, isStatic);
            if (value is not null)
                assignments.Add($"{Identifier(member.Name)} = {value},");
        }

        var creation = $"new {Code(NotAnnotated(target))}({string.Join(", ", arguments)})";
        if (assignments.Count == 0)
        {
            _writer.Line($"return {creation};");
            return;
        }

        _writer.Line($"return {creation}");
        _writer.Open();
        foreach (var assignment in assignments)
            _writer.Line(assignment);
        _writer.Close(";");
    }

    private string? ConvertMember(string parameterName, SourceMember source, ITypeSymbol targetType, ITypeSymbol targetOwner, string targetName, bool isStatic)
    {
        var value = Convert($"{parameterName}.{Identifier(source.Name)}", source.Type, targetType, isStatic, depth: 0);
        if (value is null)
        {
            Report(Diagnostics.NoConversion, _origin,
                $"{Display(source.Owner)}.{source.Name}", Display(source.Type),
                $"{Display(targetOwner)}.{targetName}", Display(targetType));
        }
        return value;
    }

    /// <summary>
    /// Returns a C# expression converting <paramref name="expression"/> from <paramref name="source"/>
    /// to <paramref name="target"/>, or null if no conversion exists.
    /// </summary>
    /// <param name="notNull">True when the caller has already established the expression is non-null.</param>
    private string? Convert(string expression, ITypeSymbol source, ITypeSymbol target, bool isStatic, int depth, bool notNull = false)
    {
        _cancellationToken.ThrowIfCancellationRequested();

        // 1. A method on the mapper (declared mapping or hand-written) always wins
        var converter = FindConverter(source, target, isStatic);
        if (converter is not null)
        {
            var call = $"{Identifier(converter.Name)}({expression})";
            return converter.Parameters[0].NullableAnnotation == NullableAnnotation.Annotated
                ? call
                : GuardNull(expression, source, call, notNull);
        }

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
            return expression;

        // 4. Enums
        if (source.TypeKind == TypeKind.Enum && target.TypeKind == TypeKind.Enum)
            return ConvertEnum(expression, (INamedTypeSymbol)source, (INamedTypeSymbol)target);

        if (source.TypeKind == TypeKind.Enum && target.SpecialType == SpecialType.System_String)
            return $"{expression}.ToString()";

        if (source.SpecialType == SpecialType.System_String && target.TypeKind == TypeKind.Enum)
            return GuardNull(expression, source, $"({Code(target)})global::System.Enum.Parse(typeof({Code(target)}), {expression})", notNull);

        // 5. Anything the language converts implicitly (numeric widening, derived -> base, implicit operators)
        if (_compilation.ClassifyConversion(source, target).IsImplicit)
            return expression;

        // 6. Nested objects get a generated method of their own
        if (IsComplex(source) && IsComplex(target))
            return GuardNull(expression, source, $"{GetOrAddAutoMethod(source, target, isStatic)}({expression})", notNull);

        return null;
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
                result = GuardNull(expression, source,
                    $"{Linq}.ToDictionary<{Code(pair)}, {Code(targetKey)}, {Code(targetValue)}>({expression}, {kv} => {key}, {kv} => {value})",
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

        var created = kind switch
        {
            CollectionKind.Array => $"{Linq}.ToArray({sequence})",
            CollectionKind.Set => $"new global::System.Collections.Generic.HashSet<{Code(targetElement)}>({sequence})",
            _ => $"{Linq}.ToList({sequence})",
        };

        result = GuardNull(expression, source, created, notNull);
        return true;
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
                Report(Diagnostics.UnmatchedEnumMember, _origin, Display(source), field.Name, Display(target));
                continue;
            }

            // Aliased values (two names, one value) would make duplicate switch arms
            if (seenValues.Add(field.ConstantValue))
                arms.Add($"{Code(source)}.{Identifier(field.Name)} => {Code(target)}.{Identifier(field.Name)}");
        }

        arms.Add($"_ => throw new global::System.ArgumentOutOfRangeException(null, {expression}, \"Value has no matching member in {Display(target)}\")");
        return $"({expression} switch {{ {string.Join(", ", arms)} }})";
    }

    private static string GuardNull(string expression, ITypeSymbol source, string conversion, bool notNull) =>
        !source.IsReferenceType || notNull
            ? conversion
            : $"({expression} is null ? default : {conversion})";

    private IMethodSymbol? FindConverter(ITypeSymbol source, ITypeSymbol target, bool isStatic) =>
        _converters.FirstOrDefault(c =>
            (!isStatic || c.IsStatic)
            && Same(c.Parameters[0].Type, source)
            && Same(c.ReturnType, target));

    private string GetOrAddAutoMethod(ITypeSymbol source, ITypeSymbol target, bool isStatic)
    {
        var asStatic = isStatic || _allConvertersStatic;
        var key = $"{Key(source)}->{Key(target)}|{asStatic}";

        if (!_autoMethods.TryGetValue(key, out var method))
        {
            method = new AutoMethod(UniqueName($"Map{source.Name}To{target.Name}"), source, target, asStatic, _origin);
            _autoMethods[key] = method;
            _pending.Enqueue(method);
        }

        return method.Name;
    }

    private string UniqueName(string name)
    {
        var candidate = name;
        for (var i = 2; !_usedNames.Add(candidate); i++)
            candidate = name + i;
        return candidate;
    }

    private MappingConfig ReadConfig(IMethodSymbol method)
    {
        var config = new MappingConfig();

        foreach (var attribute in method.GetAttributes())
        {
            var name = attribute.AttributeClass?.ToDisplayString();
            var location = attribute.ApplicationSyntaxReference?.GetSyntax(_cancellationToken).GetLocation();
            var args = attribute.ConstructorArguments;

            if (name == MapPropertyAttributeName && args.Length == 2 && args[0].Value is string source && args[1].Value is string target)
                config.Mappings.Add(new PropertyMapping(source, target, location));
            else if (name == IgnoreTargetAttributeName && args.Length == 1 && args[0].Value is string ignored)
                config.Ignored.Add(new IgnoredTarget(ignored, location));
        }

        return config;
    }

    private void ValidateConfig(MappingConfig config, ITypeSymbol source, ITypeSymbol target,
        Dictionary<string, SourceMember> sourceMembers, List<TargetMember> targetMembers, List<IMethodSymbol> constructors)
    {
        bool IsTarget(string name) =>
            targetMembers.Any(m => m.Name == name)
            || constructors.Any(c => c.Parameters.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)));

        foreach (var mapping in config.Mappings)
        {
            if (!sourceMembers.ContainsKey(mapping.Source))
                Report(Diagnostics.UnknownMember, mapping.Location, mapping.Source, Display(source));
            if (!IsTarget(mapping.Target))
                Report(Diagnostics.UnknownMember, mapping.Location, mapping.Target, Display(target));
        }

        foreach (var ignored in config.Ignored)
        {
            if (!IsTarget(ignored.Target))
                Report(Diagnostics.UnknownMember, ignored.Location, ignored.Target, Display(target));
        }
    }

    private IMethodSymbol? SelectConstructor(List<IMethodSymbol> constructors, Dictionary<string, SourceMember> sourceMembers, MappingConfig config)
    {
        var parameterless = constructors.FirstOrDefault(c => c.Parameters.Length == 0);
        if (parameterless is not null)
            return parameterless;

        // Otherwise the widest constructor (e.g. a positional record's) whose parameters can all be satisfied
        return constructors
            .OrderByDescending(c => c.Parameters.Length)
            .FirstOrDefault(c => c.Parameters.All(p =>
                p.HasExplicitDefaultValue || ResolveSource(p.Name, sourceMembers, config, ignoreCase: true) is not null));
    }

    private static SourceMember? ResolveSource(string targetName, Dictionary<string, SourceMember> sourceMembers, MappingConfig config, bool ignoreCase)
    {
        var sourceName = config.FindSource(targetName, ignoreCase) ?? targetName;

        if (sourceMembers.TryGetValue(sourceName, out var member))
            return member;

        return ignoreCase
            ? sourceMembers.Values.FirstOrDefault(m => string.Equals(m.Name, sourceName, StringComparison.OrdinalIgnoreCase))
            : null;
    }

    private Dictionary<string, SourceMember> GetSourceMembers(ITypeSymbol type)
    {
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

        return members;
    }

    private List<TargetMember> GetTargetMembers(ITypeSymbol type)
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
                        members.Add(new TargetMember(property.Name, property.Type));
                        break;
                    case IFieldSymbol { IsImplicitlyDeclared: false, IsReadOnly: false, IsConst: false } field when IsAccessible(field) && seen.Add(field.Name):
                        members.Add(new TargetMember(field.Name, field.Type));
                        break;
                }
            }
        }

        return members;
    }

    private static IEnumerable<ITypeSymbol> TypeAndBaseTypes(ITypeSymbol type)
    {
        for (ITypeSymbol? current = type;
             current is not null && current.SpecialType is not (SpecialType.System_Object or SpecialType.System_ValueType);
             current = current.BaseType)
        {
            yield return current;
        }
    }

    private static ITypeSymbol? GetEnumerableElementType(ITypeSymbol type)
    {
        if (type is IArrayTypeSymbol array)
            return array.ElementType;

        if (type is INamedTypeSymbol named && named.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T)
            return named.TypeArguments[0];

        return type.AllInterfaces
            .FirstOrDefault(i => i.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T)
            ?.TypeArguments[0];
    }

    private ITypeSymbol? GetCollectionElementType(ITypeSymbol type, out CollectionKind kind)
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

    private bool IsDictionary(INamedTypeSymbol type)
    {
        var definition = type.OriginalDefinition;
        return Same(definition, _dictionary) || Same(definition, _iDictionary) || Same(definition, _iReadOnlyDictionary);
    }

    /// <summary>
    /// A user-defined class/struct whose members can be mapped one by one. Framework types
    /// (System.*) and collections are excluded so they never get member-wise mapped by accident.
    /// </summary>
    private static bool IsComplex(ITypeSymbol type)
    {
        if (type is not INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Struct or TypeKind.Interface, SpecialType: SpecialType.None } named)
            return false;

        var ns = named.ContainingNamespace?.ToDisplayString() ?? "";
        if (ns == "System" || ns.StartsWith("System.", StringComparison.Ordinal))
            return false;

        return !named.AllInterfaces.Any(i => i.SpecialType == SpecialType.System_Collections_IEnumerable);
    }

    private static ITypeSymbol? NullableUnderlying(ITypeSymbol type) =>
        type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
            ? nullable.TypeArguments[0]
            : null;

    private static bool IsCopyConstructor(IMethodSymbol constructor, INamedTypeSymbol type) =>
        constructor.Parameters.Length == 1 && Same(constructor.Parameters[0].Type, type);

    private bool IsPartial(INamedTypeSymbol type) =>
        type.DeclaringSyntaxReferences.Any(r =>
            r.GetSyntax(_cancellationToken) is TypeDeclarationSyntax declaration
            && declaration.Modifiers.Any(SyntaxKind.PartialKeyword));

    private bool IsAccessible(ISymbol symbol) => _compilation.IsSymbolAccessibleWithin(symbol, _mapper);

    private static bool Same(ITypeSymbol? a, ITypeSymbol? b) => SymbolEqualityComparer.Default.Equals(a, b);

    private static ITypeSymbol NotAnnotated(ITypeSymbol type) =>
        type.IsReferenceType ? type.WithNullableAnnotation(NullableAnnotation.NotAnnotated) : type;

    private static string Code(ITypeSymbol type) => type.ToDisplayString(TypeFormat);

    private static string Display(ITypeSymbol type) => type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);

    private static string Key(ITypeSymbol type) => type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

    private static string Identifier(string name) =>
        SyntaxFacts.IsReservedKeyword(SyntaxFacts.GetKeywordKind(name)) ? "@" + name : name;

    private static string TypeKeyword(INamedTypeSymbol type) => type.TypeKind switch
    {
        TypeKind.Struct => type.IsRecord ? "record struct" : "struct",
        TypeKind.Interface => "interface",
        _ => type.IsRecord ? "record" : "class",
    };

    private static string AccessibilityKeyword(Accessibility accessibility) => accessibility switch
    {
        Accessibility.Public => "public ",
        Accessibility.Internal => "internal ",
        Accessibility.Private => "private ",
        Accessibility.Protected => "protected ",
        Accessibility.ProtectedOrInternal => "protected internal ",
        Accessibility.ProtectedAndInternal => "private protected ",
        _ => "",
    };

    private void Report(DiagnosticDescriptor descriptor, Location? location, params string[] args)
    {
        var diagnostic = DiagnosticInfo.Create(descriptor, location, args);
        if (_reported.Add(diagnostic))
            _diagnostics.Add(diagnostic);
    }

    private MapperResult Result(string hintName, string? source) =>
        new(hintName, source, new EquatableArray<DiagnosticInfo>(_diagnostics.ToArray()));

    private enum CollectionKind
    {
        List,
        Array,
        Set,
    }

    private sealed record SourceMember(string Name, ITypeSymbol Type, ITypeSymbol Owner);

    private sealed record TargetMember(string Name, ITypeSymbol Type);

    private sealed record AutoMethod(string Name, ITypeSymbol Source, ITypeSymbol Target, bool IsStatic, Location? Origin);

    private sealed record PropertyMapping(string Source, string Target, Location? Location);

    private sealed record IgnoredTarget(string Target, Location? Location);

    private sealed class MappingConfig
    {
        public static readonly MappingConfig Empty = new();

        public List<PropertyMapping> Mappings { get; } = new();

        public List<IgnoredTarget> Ignored { get; } = new();

        public bool IsIgnored(string target) => Ignored.Any(i => i.Target == target);

        public string? FindSource(string target, bool ignoreCase) =>
            Mappings.LastOrDefault(m => string.Equals(m.Target, target, ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))?.Source;
    }
}
