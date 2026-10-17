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
/// With PreserveReferences, every mapping goes through a private "core" method taking a ReferenceTracker,
/// which registers each target before mapping its members so cycles resolve to the same instance.
/// </remarks>
internal sealed class MapperEmitter
{
    private const string MapperAttributeName = "PutridParrot.Mapper.MapperAttribute";
    private const string MapPropertyAttributeName = "PutridParrot.Mapper.MapPropertyAttribute";
    private const string MapPropertyFromSourceAttributeName = "PutridParrot.Mapper.MapPropertyFromSourceAttribute";
    private const string IgnoreTargetAttributeName = "PutridParrot.Mapper.MapperIgnoreTargetAttribute";
    private const string ReferenceTrackerType = "global::PutridParrot.Mapper.ReferenceTracker";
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
    private readonly Dictionary<IMethodSymbol, string> _coreMethods = new(SymbolEqualityComparer.Default);
    private readonly Dictionary<ITypeSymbol, Dictionary<string, SourceMember>> _sourceMemberCache = new(SymbolEqualityComparer.Default);
    private readonly Dictionary<string, MappingMethod> _autoMethods = new(StringComparer.Ordinal);
    private readonly Queue<MappingMethod> _pending = new();
    private readonly HashSet<string> _usedNames;
    private readonly INamedTypeSymbol? _list;
    private readonly INamedTypeSymbol? _hashSet;
    private readonly INamedTypeSymbol? _iSet;
    private readonly INamedTypeSymbol? _iReadOnlySet;
    private readonly INamedTypeSymbol? _dictionary;
    private readonly INamedTypeSymbol? _iDictionary;
    private readonly INamedTypeSymbol? _iReadOnlyDictionary;
    private readonly INamedTypeSymbol? _keyValuePair;
    private bool _preserveReferences;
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

    private string RefsParameter => _preserveReferences ? $", {ReferenceTrackerType} refs" : "";

    private string RefsArgument => _preserveReferences ? ", refs" : "";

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

        _preserveReferences = _mapper.GetAttributes()
            .Where(a => a.AttributeClass?.ToDisplayString() == MapperAttributeName)
            .SelectMany(a => a.NamedArguments)
            .Any(a => a.Key == "PreserveReferences" && a.Value.Value is true);

        var toGenerate = CollectMethods();
        if (toGenerate.Count == 0)
            return Result(hintName, null);

        _allConvertersStatic = _converters.All(c => c.IsStatic);

        // Core names are needed up front: any mapping may call any declared mapping's core.
        // Same-named declared methods differ by parameter type, so their cores can overload too.
        if (_preserveReferences)
        {
            var userMemberNames = new HashSet<string>(_mapper.MemberNames, StringComparer.Ordinal);
            foreach (var method in toGenerate)
            {
                var core = method.Name + "Core";
                _coreMethods[method] = userMemberNames.Contains(core) ? UniqueName(core) : core;
                _usedNames.Add(core);
            }
        }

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
            WriteMappingMethod(_pending.Dequeue());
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
        var methods = _mapper.GetMembers().OfType<IMethodSymbol>().Where(m => m.MethodKind == MethodKind.Ordinary).ToList();

        // Methods named by Use = ... are per-member transforms, not type-wide converters;
        // otherwise a string -> string transform would apply to every string member
        var useMethods = new HashSet<string>(
            methods.SelectMany(m => m.GetAttributes()).Select(GetUse).OfType<string>(),
            StringComparer.Ordinal);

        foreach (var method in methods)
        {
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

            // Every other single-argument method on the mapper (declared mappings and hand-written
            // methods alike) is used to convert members of matching types
            if (isMappingShape && !useMethods.Contains(method.Name))
                _converters.Add(method);
        }

        return toGenerate;
    }

    private void WriteDeclaredMethod(IMethodSymbol method)
    {
        _origin = method.Locations.FirstOrDefault();

        var parameter = method.Parameters[0];
        var parameterName = Identifier(parameter.Name);
        var config = ReadConfig(method);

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

        if (_coreMethods.TryGetValue(method, out var core))
        {
            // Each top-level call gets its own tracker; nested mappings share it through the core methods
            _writer.Line($"return {core}({parameterName}, new {ReferenceTrackerType}());");
            _pending.Enqueue(new MappingMethod(core, parameter.Type, method.ReturnType, method.IsStatic, _origin, config));
        }
        else
        {
            WriteMappingBody(parameter.Type, method.ReturnType, parameterName, config, method.IsStatic);
        }

        _writer.Close();
    }

    private void WriteMappingMethod(MappingMethod method)
    {
        _origin = method.Origin;

        BeginMethod();
        _writer.Line($"private {(method.IsStatic ? "static " : "")}{Code(NotAnnotated(method.Target))} {method.Name}({Code(NotAnnotated(method.Source))} source{RefsParameter})");
        _writer.Open();
        WriteMappingBody(method.Source, method.Target, "source", method.Config, method.IsStatic);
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

        ValidateConfig(config, source, target, targetMembers, constructors);

        var constructor = SelectConstructor(constructors, source, sourceMembers, config);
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

            // No value means an optional parameter, left at its default
            var valueSource = ResolveValue(parameter.Name, source, sourceMembers, config, ignoreCase: true);
            if (valueSource is null)
                continue;

            var value = BuildValue(parameterName, source, valueSource, parameter.Type, target, parameter.Name, isStatic);
            if (value is not null)
                arguments.Add($"{Identifier(parameter.Name)}: {value}");
        }

        // With reference tracking the target must be registered before members that may lead back
        // to it are mapped, so ordinary setters become statements after construction. init/required
        // members can only be set in the initializer.
        var track = _preserveReferences && source.IsReferenceType;
        var initializers = new List<string>();
        var statements = new List<string>();

        foreach (var member in targetMembers)
        {
            if (constructorParameters.Contains(member.Name) || config.IsIgnored(member.Name))
                continue;

            var valueSource = ResolveValue(member.Name, source, sourceMembers, config, ignoreCase: false);
            if (valueSource is null)
            {
                // An explicit mapping to a missing source has already been reported as PPM004
                if (!config.HasExplicitMapping(member.Name))
                    Report(Diagnostics.UnmappedTargetMember, _origin, Display(target), member.Name, Display(source));
                continue;
            }

            var value = BuildValue(parameterName, source, valueSource, member.Type, target, member.Name, isStatic);
            if (value is null)
                continue;

            if (track && !member.InitializerOnly)
                statements.Add($"target.{Identifier(member.Name)} = {value};");
            else
                initializers.Add($"{Identifier(member.Name)} = {value},");
        }

        var targetCode = Code(NotAnnotated(target));
        var creation = $"new {targetCode}({string.Join(", ", arguments)})";

        if (!track)
        {
            WriteCreation($"return {creation}", initializers);
            return;
        }

        _writer.Line($"if (refs.TryGet<{targetCode}>({parameterName}, out var existing)) return existing;");
        WriteCreation($"var target = {creation}", initializers);
        _writer.Line($"refs.Add({parameterName}, target);");
        foreach (var statement in statements)
            _writer.Line(statement);
        _writer.Line("return target;");
    }

    private void WriteCreation(string prefix, List<string> initializers)
    {
        if (initializers.Count == 0)
        {
            _writer.Line(prefix + ";");
            return;
        }

        _writer.Line(prefix);
        _writer.Open();
        foreach (var initializer in initializers)
            _writer.Line(initializer);
        _writer.Close(";");
    }

    /// <summary>
    /// Builds the expression for one target member from its resolved source: a member path
    /// (one member, a dotted/flattened path, optionally through a Use method) or a Use method
    /// applied to the whole source object.
    /// </summary>
    private string? BuildValue(string parameterName, ITypeSymbol sourceType, ValueSource valueSource,
        ITypeSymbol targetType, ITypeSymbol targetOwner, string targetName, bool isStatic)
    {
        var path = valueSource.Path;
        var pathExpressions = new string[path.Count];
        var current = parameterName;
        for (var i = 0; i < path.Count; i++)
        {
            current = $"{current}.{Identifier(path[i].Name)}";
            pathExpressions[i] = current;
        }

        var valueType = path.Count == 0 ? sourceType : path[path.Count - 1].Type;
        var targetDescription = $"{Display(targetOwner)}.{targetName}";
        string? result;

        if (valueSource.Use is not null)
        {
            var method = FindUseMethod(valueSource.Use, valueType, isStatic);
            if (method is null)
            {
                Report(Diagnostics.InvalidUseMethod, valueSource.Location ?? _origin, valueSource.Use, Display(valueType));
                return null;
            }

            var call = $"{Identifier(method.Name)}({current})";
            result = Convert(call, method.ReturnType, targetType, isStatic, depth: 0, notNull: true);
            if (result is null)
            {
                Report(Diagnostics.NoConversion, valueSource.Location ?? _origin,
                    $"{method.Name}()", Display(method.ReturnType), targetDescription, Display(targetType));
                return null;
            }

            // The whole source is already known to be non-null; a member value isn't
            if (path.Count > 0 && method.Parameters[0].NullableAnnotation != NullableAnnotation.Annotated)
                result = GuardNull(current, valueType, result, notNull: false);
        }
        else
        {
            result = Convert(current, valueType, targetType, isStatic, depth: 0);
            if (result is null)
            {
                Report(Diagnostics.NoConversion, _origin,
                    $"{Display(path[0].Owner)}.{string.Join(".", path.Select(p => p.Name))}", Display(valueType),
                    targetDescription, Display(targetType));
                return null;
            }
        }

        // Null-safe navigation: a null part way along a path yields the target's default
        var fallback = NullableUnderlying(targetType) is not null ? "null" : "default";
        for (var i = path.Count - 2; i >= 0; i--)
        {
            if (path[i].Type.IsReferenceType)
                result = $"({pathExpressions[i]} is null ? {fallback} : {result})";
        }

        return result;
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
            if (_coreMethods.TryGetValue(converter, out var core))
                return GuardNull(expression, source, $"{core}({expression}, refs)", notNull);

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
            return GuardNull(expression, source, $"{GetOrAddAutoMethod(source, target, isStatic)}({expression}{RefsArgument})", notNull);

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

    private IMethodSymbol? FindUseMethod(string name, ITypeSymbol argumentType, bool isStatic) =>
        _mapper.GetMembers(name).OfType<IMethodSymbol>().FirstOrDefault(m =>
            m.MethodKind == MethodKind.Ordinary
            && m.Parameters.Length == 1
            && m.Parameters[0].RefKind == RefKind.None
            && !m.ReturnsVoid
            && !m.IsGenericMethod
            && (!isStatic || m.IsStatic)
            && _compilation.ClassifyConversion(argumentType, m.Parameters[0].Type).IsImplicit);

    private string GetOrAddAutoMethod(ITypeSymbol source, ITypeSymbol target, bool isStatic)
    {
        var asStatic = isStatic || _allConvertersStatic;
        var key = $"{Key(source)}->{Key(target)}|{asStatic}";

        if (!_autoMethods.TryGetValue(key, out var method))
        {
            method = new MappingMethod(UniqueName($"Map{source.Name}To{target.Name}"), source, target, asStatic, _origin, MappingConfig.Empty);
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

    private static string? GetUse(AttributeData attribute) =>
        attribute.NamedArguments.FirstOrDefault(a => a.Key == "Use").Value.Value as string;

    private MappingConfig ReadConfig(IMethodSymbol method)
    {
        var config = new MappingConfig();

        foreach (var attribute in method.GetAttributes())
        {
            var name = attribute.AttributeClass?.ToDisplayString();
            var location = attribute.ApplicationSyntaxReference?.GetSyntax(_cancellationToken).GetLocation();
            var args = attribute.ConstructorArguments;

            if (name == MapPropertyAttributeName && args.Length == 2 && args[0].Value is string source && args[1].Value is string target)
                config.Mappings.Add(new PropertyMapping(source, target, GetUse(attribute), location));
            else if (name == MapPropertyFromSourceAttributeName && args.Length == 1 && args[0].Value is string computed)
                config.FromSource.Add(new SourceMapping(computed, GetUse(attribute), location));
            else if (name == IgnoreTargetAttributeName && args.Length == 1 && args[0].Value is string ignored)
                config.Ignored.Add(new IgnoredTarget(ignored, location));
        }

        return config;
    }

    private void ValidateConfig(MappingConfig config, ITypeSymbol source, ITypeSymbol target,
        List<TargetMember> targetMembers, List<IMethodSymbol> constructors)
    {
        bool IsTarget(string name) =>
            targetMembers.Any(m => m.Name == name)
            || constructors.Any(c => c.Parameters.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)));

        foreach (var mapping in config.Mappings)
        {
            if (ResolvePath(source, mapping.Source) is null)
                Report(Diagnostics.UnknownMember, mapping.Location, mapping.Source, Display(source));
            if (!IsTarget(mapping.Target))
                Report(Diagnostics.UnknownMember, mapping.Location, mapping.Target, Display(target));
        }

        foreach (var mapping in config.FromSource)
        {
            if (!IsTarget(mapping.Target))
                Report(Diagnostics.UnknownMember, mapping.Location, mapping.Target, Display(target));
            if (mapping.Use is null)
                Report(Diagnostics.InvalidUseMethod, mapping.Location, "(not set)", Display(source));
        }

        foreach (var ignored in config.Ignored)
        {
            if (!IsTarget(ignored.Target))
                Report(Diagnostics.UnknownMember, ignored.Location, ignored.Target, Display(target));
        }
    }

    private IMethodSymbol? SelectConstructor(List<IMethodSymbol> constructors, ITypeSymbol source,
        Dictionary<string, SourceMember> sourceMembers, MappingConfig config)
    {
        var parameterless = constructors.FirstOrDefault(c => c.Parameters.Length == 0);
        if (parameterless is not null)
            return parameterless;

        // Otherwise the widest constructor (e.g. a positional record's) whose parameters can all be satisfied
        return constructors
            .OrderByDescending(c => c.Parameters.Length)
            .FirstOrDefault(c => c.Parameters.All(p =>
                p.HasExplicitDefaultValue || ResolveValue(p.Name, source, sourceMembers, config, ignoreCase: true) is not null));
    }

    /// <summary>
    /// Finds where a target member's value comes from, in priority order: [MapPropertyFromSource],
    /// [MapProperty], a same-named source member, then a flattened path (AddressStreet -> Address.Street).
    /// </summary>
    private ValueSource? ResolveValue(string targetName, ITypeSymbol sourceType, Dictionary<string, SourceMember> sourceMembers,
        MappingConfig config, bool ignoreCase)
    {
        var comparison = ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

        var fromSource = config.FromSource.LastOrDefault(m => string.Equals(m.Target, targetName, comparison));
        if (fromSource is not null)
            return fromSource.Use is null ? null : new ValueSource(Array.Empty<SourceMember>(), fromSource.Use, fromSource.Location);

        var mapping = config.Mappings.LastOrDefault(m => string.Equals(m.Target, targetName, comparison));
        if (mapping is not null)
        {
            var mappedPath = ResolvePath(sourceType, mapping.Source);
            return mappedPath is null ? null : new ValueSource(mappedPath, mapping.Use, mapping.Location);
        }

        var member = FindMember(sourceMembers, targetName, comparison);
        if (member is not null)
            return new ValueSource(new[] { member }, null, null);

        var flattened = TryFlatten(sourceMembers, targetName, comparison);
        return flattened is null ? null : new ValueSource(flattened, null, null);
    }

    private List<SourceMember>? ResolvePath(ITypeSymbol type, string path)
    {
        var result = new List<SourceMember>();
        var current = type;

        foreach (var part in path.Split('.'))
        {
            if (!GetSourceMembers(current).TryGetValue(part.Trim(), out var member))
                return null;

            result.Add(member);
            current = member.Type;
        }

        return result;
    }

    private List<SourceMember>? TryFlatten(Dictionary<string, SourceMember> sourceMembers, string targetName, StringComparison comparison)
    {
        // Longest prefix first, so "AddressLine1" prefers a member "AddressLine" over "Address"
        foreach (var member in sourceMembers.Values.OrderByDescending(m => m.Name.Length))
        {
            if (targetName.Length <= member.Name.Length
                || !targetName.StartsWith(member.Name, comparison)
                || !IsComplex(member.Type))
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

    private static SourceMember? FindMember(Dictionary<string, SourceMember> members, string name, StringComparison comparison)
    {
        if (members.TryGetValue(name, out var member))
            return member;

        return comparison == StringComparison.Ordinal
            ? null
            : members.Values.FirstOrDefault(m => string.Equals(m.Name, name, comparison));
    }

    private Dictionary<string, SourceMember> GetSourceMembers(ITypeSymbol type)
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
                        members.Add(new TargetMember(property.Name, property.Type, setter.IsInitOnly || property.IsRequired));
                        break;
                    case IFieldSymbol { IsImplicitlyDeclared: false, IsReadOnly: false, IsConst: false } field when IsAccessible(field) && seen.Add(field.Name):
                        members.Add(new TargetMember(field.Name, field.Type, field.IsRequired));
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

    /// <param name="InitializerOnly">init-only or required, so it can only be set in an object initializer.</param>
    private sealed record TargetMember(string Name, ITypeSymbol Type, bool InitializerOnly);

    /// <summary>A private generated method: an auto-mapped nested pair, or a declared method's reference-tracking core.</summary>
    private sealed record MappingMethod(string Name, ITypeSymbol Source, ITypeSymbol Target, bool IsStatic, Location? Origin, MappingConfig Config);

    /// <summary>Where a target value comes from: a member path (empty = the whole source), optionally through a Use method.</summary>
    private sealed record ValueSource(IReadOnlyList<SourceMember> Path, string? Use, Location? Location);

    private sealed record PropertyMapping(string Source, string Target, string? Use, Location? Location);

    private sealed record SourceMapping(string Target, string? Use, Location? Location);

    private sealed record IgnoredTarget(string Target, Location? Location);

    private sealed class MappingConfig
    {
        public static readonly MappingConfig Empty = new();

        public List<PropertyMapping> Mappings { get; } = new();

        public List<SourceMapping> FromSource { get; } = new();

        public List<IgnoredTarget> Ignored { get; } = new();

        public bool IsIgnored(string target) => Ignored.Any(i => i.Target == target);

        public bool HasExplicitMapping(string target) =>
            Mappings.Any(m => m.Target == target) || FromSource.Any(m => m.Target == target);
    }
}
