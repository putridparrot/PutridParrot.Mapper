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
/// Member conversions are resolved in priority order (see <see cref="MappingEmitterBase.Convert"/>), and nested object graphs
/// that have no explicit mapping method get a private generated method of their own.
/// With PreserveReferences, every mapping goes through a private "core" method taking a ReferenceTracker,
/// which registers each target before mapping its members so cycles resolve to the same instance.
/// Partial methods taking a source and a target (see <see cref="IsUpdateShape"/>) assign to the target's members instead, and partial methods from
/// IQueryable to IQueryable become a Select with everything inlined.
/// </remarks>
internal sealed class MapperEmitter : MappingEmitterBase
{
    private const string MapperAttributeName = "PutridParrot.Mapper.MapperAttribute";
    private const string MapPropertyAttributeName = "PutridParrot.Mapper.MapPropertyAttribute";
    private const string MapPropertyFromSourceAttributeName = "PutridParrot.Mapper.MapPropertyFromSourceAttribute";
    private const string MapToAttributeName = "PutridParrot.Mapper.MapToAttribute";
    private const string IgnoreTargetAttributeName = "PutridParrot.Mapper.MapperIgnoreTargetAttribute";
    private const string ReferenceTrackerType = "global::PutridParrot.Mapper.ReferenceTracker";

    private readonly INamedTypeSymbol _mapper;
    private readonly CodeWriter _writer = new();
    private readonly List<IMethodSymbol> _converters = new();
    private readonly List<MapToMethod> _mapTo = new();
    private readonly List<IMethodSymbol> _updateMethods = new();
    private readonly List<IMethodSymbol> _projections = new();
    private readonly Dictionary<IMethodSymbol, string> _coreMethods = new(SymbolEqualityComparer.Default);
    private readonly Dictionary<string, MappingMethod> _autoMethods = new(StringComparer.Ordinal);
    private readonly Queue<MappingMethod> _pending = new();
    private readonly HashSet<string> _usedNames;
    private IMethodSymbol? _excludedConverter;
    private bool _preserveReferences;
    private bool _allConvertersStatic;
    private bool _firstMethod = true;
    private int _valueIndex;
    private ProjectionScope? _projection;

    private MapperEmitter(INamedTypeSymbol mapper, CSharpCompilation compilation, CancellationToken cancellationToken)
        : base(compilation, mapper, cancellationToken)
    {
        _mapper = mapper;
        _usedNames = new HashSet<string>(mapper.MemberNames, StringComparer.Ordinal);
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
        if (toGenerate.Count == 0 && _updateMethods.Count == 0 && _projections.Count == 0)
            return Result(hintName, null);

        _allConvertersStatic = _converters.All(c => c.IsStatic) && _mapTo.All(m => m.Method.IsStatic);

        // Core names are needed up front: any mapping may call any declared mapping's core.
        // Same-named declared methods differ by parameter type, so their cores can overload too.
        if (_preserveReferences)
        {
            var userMemberNames = new HashSet<string>(_mapper.MemberNames, StringComparer.Ordinal);
            foreach (var method in toGenerate.Where(m => IsMemberwise(m.ReturnType)).Concat(_updateMethods))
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
            CancellationToken.ThrowIfCancellationRequested();
            WriteDeclaredMethod(method);
        }

        foreach (var method in _updateMethods)
        {
            CancellationToken.ThrowIfCancellationRequested();
            WriteDeclaredUpdateMethod(method);
        }

        foreach (var method in _projections)
        {
            CancellationToken.ThrowIfCancellationRequested();
            WriteProjectionMethod(method);
        }

        while (_pending.Count > 0)
        {
            CancellationToken.ThrowIfCancellationRequested();
            WriteMappingMethod(_pending.Dequeue());
        }

        foreach (var unused in _mapTo.Where(m => !m.Used))
        {
            ReportMapTo(unused, $"no mapping in '{_mapper.Name}' from '{Display(unused.Method.Parameters[0].Type)}' " +
                                $"has a target member '{unused.Target}'");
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

            var isMapTo = false;
            foreach (var attribute in method.GetAttributes().Where(a => a.AttributeClass?.ToDisplayString() == MapToAttributeName))
            {
                if (attribute.ConstructorArguments.Length != 1 || attribute.ConstructorArguments[0].Value is not string target)
                    continue;

                isMapTo = true;
                var mapTo = new MapToMethod(method, target, attribute.ApplicationSyntaxReference?.GetSyntax(CancellationToken).GetLocation());
                if (isMappingShape)
                    _mapTo.Add(mapTo);
                else
                    ReportMapTo(mapTo, "it must take the source object as its only parameter, return a value and not be generic");
            }

            if (method.IsPartialDefinition && method.PartialImplementationPart is null)
            {
                if (isMappingShape && IsProjectionShape(method))
                {
                    _projections.Add(method);
                    continue;
                }

                if (isMappingShape)
                {
                    toGenerate.Add(method);
                }
                else if (IsUpdateShape(method))
                {
                    _updateMethods.Add(method);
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
            if (isMappingShape && !isMapTo && !useMethods.Contains(method.Name))
                _converters.Add(method);
        }

        return toGenerate;
    }

    // ---- Projections --------------------------------------------------------------------------------

    private static bool IsProjectionShape(IMethodSymbol method) =>
        QueryElement(method.Parameters[0].Type) is { } source && QueryElement(method.ReturnType) is { } target
        && IsComplex(source) && IsComplex(target);

    private static ITypeSymbol? QueryElement(ITypeSymbol type) =>
        type is INamedTypeSymbol { IsGenericType: true, Name: "IQueryable", TypeArguments.Length: 1 } query
        && query.ContainingNamespace.ToDisplayString() == "System.Linq"
            ? query.TypeArguments[0]
            : null;

    /// <summary>
    /// Writes IQueryable&lt;S&gt; -> IQueryable&lt;D&gt; as a Select with an expression the query provider can translate. Nested
    /// objects and the user's methods are inlined, as a provider can't see into method calls.
    /// </summary>
    private void WriteProjectionMethod(IMethodSymbol method)
    {
        Origin = method.Locations.FirstOrDefault();
        _projection = new ProjectionScope(method.Name);

        var parameter = method.Parameters[0];
        var parameterName = Identifier(parameter.Name);
        var source = QueryElement(parameter.Type)!;
        var target = QueryElement(method.ReturnType)!;

        var config = ReadConfig(method);
        if (config.IsEmpty)
            config = DeclaredConfig(source, target);

        var initializers = new List<string>();
        var creation = ProjectObject("__source", source, target, config, depth: 0, initializers);

        BeginMethod();
        if (_projection.Targets.Count > 0)
            WriteTrimmingAttributes(_writer, _projection.Targets.ToArray());
        _writer.Line($"{Modifiers(method)}partial {Code(method.ReturnType)} {Identifier(method.Name)}" +
                     $"({(method.IsExtensionMethod ? "this " : "")}{Code(parameter.Type)} {parameterName})");
        _writer.Open();
        _writer.Line($"if ({parameterName} is null) throw new global::System.ArgumentNullException(nameof({parameterName}));");

        if (creation is null)
        {
            _writer.Line("throw new global::System.NotSupportedException();");
        }
        else
        {
            _writer.Line($"return global::System.Linq.Queryable.Select<{Code(source)}, {Code(target)}>({parameterName}, __source => {creation}");
            _writer.Open();
            foreach (var initializer in initializers)
                _writer.Line(initializer + ",");
            _writer.Close(");");
        }

        _writer.Close();
        _projection = null;
    }

    /// <summary>The attributes of the mapping method declared for these types, so projections follow the same rules.</summary>
    private MappingConfig DeclaredConfig(ITypeSymbol source, ITypeSymbol target) =>
        _converters.FirstOrDefault(c => c.IsPartialDefinition && Same(c.Parameters[0].Type, source) && Same(c.ReturnType, target)) is { } declared
            ? ReadConfig(declared)
            : MappingConfig.Empty;

    /// <summary>Returns <c>new Target(arguments)</c> and adds its <c>Member = value</c> initializers, or null if it can't be built.</summary>
    private string? ProjectObject(string expression, ITypeSymbol source, ITypeSymbol target, MappingConfig config, int depth, List<string> initializers)
    {
        var sourceMembers = GetSourceMembers(source);
        var targetMembers = GetTargetMembers(target);
        var constructors = target is INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Struct, IsAbstract: false } targetType
            ? GetConstructors(targetType)
            : new List<IMethodSymbol>();

        ValidateConfig(config, source, target, targetMembers, constructors);
        ValidateMapTo(source, targetMembers, constructors, isStatic: false);

        var constructor = SelectConstructor(constructors,
            p => ResolveValue(p.Name, source, sourceMembers, config, isStatic: false, ignoreCase: true) is not null);
        if (constructor is null)
        {
            Report(Diagnostics.NoUsableConstructor, Origin, Display(target), Display(source));
            return null;
        }

        _projection!.Path.Push((source, target));

        var arguments = constructor.Parameters
            .Select(p => ResolveValue(p.Name, source, sourceMembers, config, isStatic: false, ignoreCase: true) is { } value
                ? ProjectValue(expression, source, value, target, p.Name, p.Type, depth)
                : DefaultValue(p))
            .ToList();

        foreach (var member in targetMembers.Where(m => !config.IsIgnored(m.Name)
            && !constructor.Parameters.Any(p => string.Equals(p.Name, m.Name, StringComparison.OrdinalIgnoreCase))))
        {
            if (ResolveValue(member.Name, source, sourceMembers, config, isStatic: false, ignoreCase: false) is { } value)
                initializers.Add($"{Identifier(member.Name)} = {ProjectValue(expression, source, value, target, member.Name, member.Type, depth)}");
            else if (!config.HasExplicitMapping(member.Name))
                Report(Diagnostics.UnmappedTargetMember, Origin, Display(target), member.Name, Display(source));
        }

        _projection.Path.Pop();
        if (initializers.Count > 0)
            _projection.Targets.Add(target.WithNullableAnnotation(NullableAnnotation.None));

        return $"new {Code(NotAnnotated(target))}({string.Join(", ", arguments)})";
    }

    /// <summary>One member's value. What can't be translated is reported, leaving the default so that the rest still compiles.</summary>
    private string ProjectValue(string expression, ITypeSymbol sourceType, ValueSource valueSource, ITypeSymbol owner, string name, ITypeSymbol type, int depth)
    {
        ProjectionFailure = null;
        var raw = valueSource.Path.Aggregate(expression, (current, member) => $"{current}.{Identifier(member.Name)}");
        var rawType = valueSource.Path.Count == 0 ? sourceType : valueSource.Path[valueSource.Path.Count - 1].Type;
        var description = $"{Display(owner)}.{name}";
        string? result;

        if (valueSource.Use is not null || valueSource.Method is not null)
        {
            var method = valueSource.Method ?? FindUseMethod(valueSource.Use!, rawType, isStatic: false);
            if (method is null)
            {
                Report(Diagnostics.InvalidUseMethod, valueSource.Location ?? Origin, valueSource.Use!, Display(rawType));
                return $"default({Code(type)})";
            }

            var call = ProjectCall(method, raw, rawType, depth, guardNull: valueSource.Path.Count > 0);
            result = call is null ? null : Project(call, method.ReturnType, type, depth);
        }
        else if (_projection!.Contains(rawType, type))
        {
            Report(Diagnostics.RecursiveProjection, Origin, _projection.MethodName, description, Display(sourceType), Display(owner));
            return $"default({Code(type)})";
        }
        else
        {
            result = Project(raw, rawType, type, depth);
        }

        if (result is not null)
            return result;

        Report(Diagnostics.CannotProject, Origin, _projection!.MethodName, description,
            ProjectionFailure ?? $"there's no conversion from '{Display(rawType)}' to '{Display(type)}' that a query can use");
        return $"default({Code(type)})";
    }

    /// <summary>The body of a method on the mapper applied to an expression, or null if it can't be translated.</summary>
    private string? ProjectCall(IMethodSymbol method, string argument, ITypeSymbol argumentType, int depth, bool guardNull)
    {
        if (method.IsPartialDefinition && method.PartialImplementationPart is null)
        {
            return IsMemberwise(method.ReturnType)
                ? ProjectNested(argument, argumentType, method.ReturnType, ReadConfig(method), depth)
                : Project(argument, argumentType, method.ReturnType, depth);
        }

        var body = ExpressionInliner.TryInlineMethod(Compilation, method.PartialImplementationPart ?? method, argument, _mapper, CancellationToken, out var failure);
        ProjectionFailure = failure;

        // As when mapping objects, a null isn't passed to a method that doesn't accept it. (Collections are never null in a query.)
        var parameter = method.Parameters[0];
        return body is not null && guardNull && argumentType.IsReferenceType && parameter.NullableAnnotation != NullableAnnotation.Annotated
               && (IsComplex(argumentType) || argumentType.SpecialType == SpecialType.System_String)
            ? $"({argument} == null ? default({Code(method.ReturnType)}) : {body})"
            : body;
    }

    private string? ProjectNested(string expression, ITypeSymbol source, ITypeSymbol target, MappingConfig config, int depth)
    {
        if (_projection!.Contains(source, target))
        {
            ProjectionFailure = $"it leads back to '{Display(source)}' through a collection, and a query can't recurse";
            return null;
        }

        var initializers = new List<string>();
        var creation = ProjectObject(expression, source, target, config, depth, initializers);
        if (creation is null)
            return null;

        if (initializers.Count > 0)
            creation += $" {{ {string.Join(", ", initializers)} }}";

        return source.IsReferenceType ? $"({expression} == null ? default({Code(NotAnnotated(target))}) : {creation})" : creation;
    }

    protected override bool TryProjectWithMethod(string expression, ITypeSymbol source, ITypeSymbol target, int depth, out string? result)
    {
        result = null;
        if (_converters.FirstOrDefault(c => Same(c.Parameters[0].Type, source) && Same(c.ReturnType, target)) is not { } converter)
            return false;

        // Generated conversions of simple values and collections are repeated here in a form queries allow
        if (converter.IsPartialDefinition && converter.PartialImplementationPart is null && !IsMemberwise(target))
            return false;

        result = ProjectCall(converter, expression, source, depth, guardNull: true);
        return true;
    }

    protected override string? ProjectComplex(string expression, ITypeSymbol source, ITypeSymbol target, int depth) =>
        IsComplex(target) ? ProjectNested(expression, source, target, MappingConfig.Empty, depth) : null;

    /// <summary>State for the projection method being written.</summary>
    private sealed class ProjectionScope
    {
        public ProjectionScope(string methodName) => MethodName = methodName;

        public string MethodName { get; }

        /// <summary>The mappings being inlined, outermost first. One can't appear inside itself.</summary>
        public Stack<(ITypeSymbol Source, ITypeSymbol Target)> Path { get; } = new();

        /// <summary>Types whose members the expression sets.</summary>
        public HashSet<ITypeSymbol> Targets { get; } = new(SymbolEqualityComparer.Default);

        public bool Contains(ITypeSymbol source, ITypeSymbol target) => Path.Any(p => Same(p.Source, source) && Same(p.Target, target));
    }

    // ---- Updates ------------------------------------------------------------------------------------

    /// <summary>
    /// A method that updates an existing object: (source, target), returning void or the target. The target must be
    /// a class, as changes to a struct parameter would be lost.
    /// </summary>
    private bool IsUpdateShape(IMethodSymbol method) =>
        method.Parameters.Length == 2
        && method.Parameters.All(p => p.RefKind == RefKind.None)
        && !method.IsGenericMethod
        && method.RefKind == RefKind.None
        && method.Parameters[1].Type.TypeKind == TypeKind.Class
        && IsComplex(method.Parameters[0].Type)
        && IsComplex(method.Parameters[1].Type)
        && (method.ReturnsVoid ? HasAccessibilityModifier(method) : Same(method.ReturnType, method.Parameters[1].Type));

    /// <summary>Without one, a void partial method is an optional hook that needn't be implemented.</summary>
    private bool HasAccessibilityModifier(IMethodSymbol method) =>
        method.DeclaringSyntaxReferences.Any(r =>
            r.GetSyntax(CancellationToken) is MethodDeclarationSyntax declaration
            && declaration.Modifiers.Any(m => m.Kind() is SyntaxKind.PublicKeyword or SyntaxKind.InternalKeyword
                or SyntaxKind.ProtectedKeyword or SyntaxKind.PrivateKeyword));

    private static string Modifiers(IMethodSymbol method) =>
        AccessibilityKeyword(method.DeclaredAccessibility)
        + (method.IsStatic ? "static " : "")
        + (method.IsVirtual ? "virtual " : "")
        + (method.IsOverride ? "override " : "")
        + (method.IsSealed ? "sealed " : "");

    private void WriteDeclaredUpdateMethod(IMethodSymbol method)
    {
        Origin = method.Locations.FirstOrDefault();

        var source = method.Parameters[0];
        var target = method.Parameters[1];
        var sourceName = Identifier(source.Name);
        var targetName = Identifier(target.Name);
        var config = ReadConfig(method);
        var returnTarget = method.ReturnsVoid ? "return;" : $"return {targetName};";

        BeginMethod();
        _writer.Line($"{Modifiers(method)}partial {(method.ReturnsVoid ? "void" : Code(method.ReturnType))} {Identifier(method.Name)}" +
                     $"({(method.IsExtensionMethod ? "this " : "")}{Code(source.Type)} {sourceName}, {Code(target.Type)} {targetName})");
        _writer.Open();

        _writer.Line($"if ({targetName} is null) throw new global::System.ArgumentNullException(nameof({targetName}));");
        if (source.Type.IsReferenceType)
        {
            _writer.Line(source.NullableAnnotation == NullableAnnotation.Annotated
                ? $"if ({sourceName} is null) {returnTarget}"
                : $"if ({sourceName} is null) throw new global::System.ArgumentNullException(nameof({sourceName}));");
        }

        if (_coreMethods.TryGetValue(method, out var core))
        {
            _writer.Line($"{core}({sourceName}, {targetName}, new {ReferenceTrackerType}());");
            _pending.Enqueue(new MappingMethod(core, source.Type, target.Type, method.IsStatic, Origin, config, IsUpdate: true));
        }
        else
        {
            WriteUpdateBody(source.Type, target.Type, sourceName, targetName, config, method.IsStatic);
        }

        if (!method.ReturnsVoid)
            _writer.Line(returnTarget);
        _writer.Close();
    }

    private void WriteUpdateBody(ITypeSymbol source, ITypeSymbol target, string sourceName, string targetName, MappingConfig config, bool isStatic)
    {
        var sourceMembers = GetSourceMembers(source);
        var targetMembers = GetTargetMembers(target);
        var noConstructors = new List<IMethodSymbol>();

        if (IsRecursive(source))
            _writer.Line(RecursionCheck(source, target));
        if (_preserveReferences && source.IsReferenceType)
            _writer.Line($"refs.Add({sourceName}, {targetName});");

        ValidateConfig(config, source, target, targetMembers, noConstructors);
        ValidateMapTo(source, targetMembers, noConstructors, isStatic);

        foreach (var member in targetMembers.Where(m => !config.IsIgnored(m.Name)))
        {
            var valueSource = ResolveValue(member.Name, source, sourceMembers, config, isStatic, ignoreCase: false);
            if (valueSource is null)
            {
                if (!config.HasExplicitMapping(member.Name))
                    Report(Diagnostics.UnmappedTargetMember, Origin, Display(target), member.Name, Display(source));
                continue;
            }

            if (member.InitOnly)
            {
                Report(Diagnostics.InitOnlyMemberNotUpdated, Origin, Display(target), member.Name, UpdateName(source, target));
                continue;
            }

            var targetMember = $"{targetName}.{Identifier(member.Name)}";
            if (TryWriteNestedUpdate(sourceName, valueSource, targetMember, member, isStatic))
                continue;

            var value = BuildValue(sourceName, source, valueSource, member.Type, target, member.Name, isStatic);
            if (value is not null)
                _writer.Line($"{targetMember} = {value};");
        }
    }

    /// <summary>
    /// When the mapper declares an update method for a nested object's types, updates the existing nested object
    /// in place rather than replacing it. Returns false when that doesn't apply.
    /// </summary>
    private bool TryWriteNestedUpdate(string sourceName, ValueSource valueSource, string targetMember, TargetMember member, bool isStatic)
    {
        if (valueSource.Use is not null || valueSource.Method is not null || valueSource.Path.Count == 0)
            return false;

        var type = valueSource.Path[valueSource.Path.Count - 1].Type;
        var update = !type.IsReferenceType ? null : _updateMethods.FirstOrDefault(m =>
            (!isStatic || m.IsStatic) && Same(m.Parameters[0].Type, type) && Same(m.Parameters[1].Type, member.Type));
        if (update is null)
            return false;

        var index = _valueIndex++;
        var value = $"__source{index}";
        var created = Convert(value, type, member.Type, isStatic, depth: 0, notNull: true);
        if (created is null)
            return false;

        var current = sourceName;
        var expressions = valueSource.Path.Select(p => current = $"{current}.{Identifier(p.Name)}").ToArray();
        var expression = expressions[expressions.Length - 1];
        for (var i = expressions.Length - 2; i >= 0; i--)
        {
            if (valueSource.Path[i].Type.IsReferenceType)
                expression = $"({expressions[i]} is null ? default : {expression})";
        }

        var call = _coreMethods.TryGetValue(update, out var core)
            ? $"{core}({value}, __target{index}, refs)"
            : $"{Identifier(update.Name)}({value}, __target{index})";

        _writer.Line($"var {value} = {expression};");
        _writer.Line($"if ({value} is null) {targetMember} = default;");
        if (_preserveReferences)
            _writer.Line($"else if (refs.TryGet<{Code(NotAnnotated(member.Type))}>({value}, out var __mapped{index})) {targetMember} = __mapped{index};");
        _writer.Line($"else if ({targetMember} is {{ }} __target{index}) {call};");
        _writer.Line($"else {targetMember} = {created};");
        return true;
    }

    private string UpdateName(ITypeSymbol source, ITypeSymbol target) =>
        _updateMethods.First(m => Same(m.Parameters[0].Type, source) && Same(m.Parameters[1].Type, target)).Name;

    private static string RecursionCheck(ITypeSymbol source, ITypeSymbol target) =>
        $"global::PutridParrot.Mapper.RecursionGuard.Check<{Code(NotAnnotated(source))}, {Code(NotAnnotated(target))}>();";

    private void WriteDeclaredMethod(IMethodSymbol method)
    {
        Origin = method.Locations.FirstOrDefault();

        var parameter = method.Parameters[0];
        var parameterName = Identifier(parameter.Name);
        var config = ReadConfig(method);


        BeginMethod();
        _writer.Line($"{Modifiers(method)}partial {Code(method.ReturnType)} {Identifier(method.Name)}({(method.IsExtensionMethod ? "this " : "")}{Code(parameter.Type)} {parameterName})");
        _writer.Open();

        if (parameter.Type.IsReferenceType)
        {
            _writer.Line(parameter.NullableAnnotation == NullableAnnotation.Annotated
                ? $"if ({parameterName} is null) return default;"
                : $"if ({parameterName} is null) throw new global::System.ArgumentNullException(nameof({parameterName}));");
        }

        if (!IsMemberwise(method.ReturnType))
        {
            // A collection or simple value (List<Customer> -> List<CustomerDto>, Status -> string) is a conversion,
            // not a member-by-member map; the method mustn't use itself as the converter
            _excludedConverter = method;
            var value = Convert(parameterName, parameter.Type, method.ReturnType, method.IsStatic, depth: 0, notNull: true);
            _excludedConverter = null;

            if (value is null)
            {
                Report(Diagnostics.NoConversion, Origin, parameterName, Display(parameter.Type), method.Name, Display(method.ReturnType));
                value = "throw new global::System.NotSupportedException()";
            }

            _writer.Line($"return {value};");
        }
        else if (_coreMethods.TryGetValue(method, out var core))
        {
            // Each top-level call gets its own tracker; nested mappings share it through the core methods
            _writer.Line($"return {core}({parameterName}, new {ReferenceTrackerType}());");
            _pending.Enqueue(new MappingMethod(core, parameter.Type, method.ReturnType, method.IsStatic, Origin, config));
        }
        else
        {
            WriteMappingBody(parameter.Type, method.ReturnType, parameterName, config, method.IsStatic);
        }

        _writer.Close();
    }

    private void WriteMappingMethod(MappingMethod method)
    {
        Origin = method.Origin;

        BeginMethod();
        if (method.IsUpdate)
        {
            _writer.Line($"private {(method.IsStatic ? "static " : "")}void {method.Name}" +
                         $"({Code(NotAnnotated(method.Source))} source, {Code(NotAnnotated(method.Target))} target{RefsParameter})");
            _writer.Open();
            WriteUpdateBody(method.Source, method.Target, "source", "target", method.Config, method.IsStatic);
            _writer.Close();
            return;
        }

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
            Report(Diagnostics.NoUsableConstructor, Origin, Display(target), Display(source));
            _writer.Line("throw new global::System.NotSupportedException();");
            return;
        }

        if (IsRecursive(source))
            _writer.Line(RecursionCheck(source, target));

        var constructors = GetConstructors(targetType);

        ValidateConfig(config, source, target, targetMembers, constructors);
        ValidateMapTo(source, targetMembers, constructors, isStatic);

        var constructor = SelectConstructor(constructors,
            p => ResolveValue(p.Name, source, sourceMembers, config, isStatic, ignoreCase: true) is not null);
        if (constructor is null)
        {
            Report(Diagnostics.NoUsableConstructor, Origin, Display(target), Display(source));
            _writer.Line("throw new global::System.NotSupportedException();");
            return;
        }

        var arguments = new List<string>();
        var constructorParameters = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var parameter in constructor.Parameters)
        {
            constructorParameters.Add(parameter.Name);

            // No value means an optional parameter, left at its default
            var valueSource = ResolveValue(parameter.Name, source, sourceMembers, config, isStatic, ignoreCase: true);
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

            var valueSource = ResolveValue(member.Name, source, sourceMembers, config, isStatic, ignoreCase: false);
            if (valueSource is null)
            {
                // An explicit mapping to a missing source has already been reported as PPM004
                if (!config.HasExplicitMapping(member.Name))
                    Report(Diagnostics.UnmappedTargetMember, Origin, Display(target), member.Name, Display(source));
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

    /// <summary>Whether an object graph starting at the type can lead back to the same type.</summary>
    private bool IsRecursive(ITypeSymbol type)
    {
        var seen = new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default);
        var pending = new Stack<ITypeSymbol>();
        pending.Push(type);

        while (pending.Count > 0)
        {
            foreach (var member in GetSourceMembers(pending.Pop()).Values)
            {
                foreach (var reached in ReachableObjects(member.Type))
                {
                    // A base-typed member can hold the type itself
                    if (TypeAndBaseTypes(type).Any(t => Same(t, reached)))
                        return true;
                    if (seen.Add(reached))
                        pending.Push(reached);
                }
            }
        }

        return false;
    }

    /// <summary>The mappable object types a member holds, directly or as collection elements or dictionary entries.</summary>
    private static IEnumerable<ITypeSymbol> ReachableObjects(ITypeSymbol type)
    {
        type = NullableUnderlying(type) ?? type;
        if (IsComplex(type))
            return new[] { type };

        if (type.SpecialType == SpecialType.System_String || GetEnumerableElementType(type) is not { } element || Same(element, type))
            return Enumerable.Empty<ITypeSymbol>();

        return element is INamedTypeSymbol { Name: "KeyValuePair", TypeArguments.Length: 2 } pair
            ? pair.TypeArguments.SelectMany(ReachableObjects)
            : ReachableObjects(element);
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
    /// or [MapTo] method applied to the whole source object.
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

        if (valueSource.Use is not null || valueSource.Method is not null)
        {
            var method = valueSource.Method ?? FindUseMethod(valueSource.Use!, valueType, isStatic);
            if (method is null)
            {
                Report(Diagnostics.InvalidUseMethod, valueSource.Location ?? Origin, valueSource.Use!, Display(valueType));
                return null;
            }

            // A generated mapping method must share this call's reference tracker
            var call = _coreMethods.TryGetValue(method, out var core)
                ? $"{core}({current}, refs)"
                : $"{Identifier(method.Name)}({current})";
            result = ConvertCall(call, method.ReturnType, targetType, isStatic);
            if (result is null)
            {
                Report(Diagnostics.NoConversion, valueSource.Location ?? Origin,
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
                Report(Diagnostics.NoConversion, Origin,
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

    /// <summary>Converts a method's result, calling the method once and leaving a null result unconverted.</summary>
    private string? ConvertCall(string call, ITypeSymbol returnType, ITypeSymbol targetType, bool isStatic)
    {
        var direct = Convert(call, returnType, targetType, isStatic, depth: 0, notNull: true);
        var underlying = NullableUnderlying(returnType);
        var canBeNull = underlying is not null
                        || (returnType.IsReferenceType && returnType.NullableAnnotation != NullableAnnotation.NotAnnotated);
        if (direct is null || direct == call || !canBeNull)
            return direct;

        var value = $"__value{_valueIndex++}";
        var converted = Convert(value, underlying ?? returnType, targetType, isStatic, depth: 0, notNull: true);
        return converted is null ? null : $"({call} is {{ }} {value} ? {converted} : default)";
    }

    /// <summary>Objects are mapped member by member; collections and simple values are converted.</summary>
    private static bool IsMemberwise(ITypeSymbol target) => IsComplex(target);

    protected override string? ConvertWithMethod(string expression, ITypeSymbol source, ITypeSymbol target, bool isStatic, bool notNull)
    {
        var converter = _converters.FirstOrDefault(c =>
            (!isStatic || c.IsStatic)
            && !SymbolEqualityComparer.Default.Equals(c, _excludedConverter)
            && Same(c.Parameters[0].Type, source)
            && Same(c.ReturnType, target));

        if (converter is null)
            return null;

        if (_coreMethods.TryGetValue(converter, out var core))
            return GuardNull(expression, source, $"{core}({expression}, refs)", notNull);

        var call = $"{Identifier(converter.Name)}({expression})";
        return converter.Parameters[0].NullableAnnotation == NullableAnnotation.Annotated
            ? call
            : GuardNull(expression, source, call, notNull);
    }

    protected override string? ConvertComplex(string expression, ITypeSymbol source, ITypeSymbol target, bool isStatic, bool notNull) =>
        GuardNull(expression, source, $"{GetOrAddAutoMethod(source, target, isStatic)}({expression}{RefsArgument})", notNull);

    private IMethodSymbol? FindUseMethod(string name, ITypeSymbol argumentType, bool isStatic) =>
        _mapper.GetMembers(name).OfType<IMethodSymbol>().FirstOrDefault(m =>
            m.MethodKind == MethodKind.Ordinary
            && m.Parameters.Length == 1
            && m.Parameters[0].RefKind == RefKind.None
            && !m.ReturnsVoid
            && !m.IsGenericMethod
            && (!isStatic || m.IsStatic)
            && Compilation.ClassifyConversion(argumentType, m.Parameters[0].Type).IsImplicit);

    private string GetOrAddAutoMethod(ITypeSymbol source, ITypeSymbol target, bool isStatic)
    {
        var asStatic = isStatic || _allConvertersStatic;
        var key = $"{Key(source)}->{Key(target)}|{asStatic}";

        if (!_autoMethods.TryGetValue(key, out var method))
        {
            method = new MappingMethod(UniqueName($"Map{source.Name}To{target.Name}"), source, target, asStatic, Origin, MappingConfig.Empty);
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
            var location = attribute.ApplicationSyntaxReference?.GetSyntax(CancellationToken).GetLocation();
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

    private static bool IsTargetMember(string name, List<TargetMember> targetMembers, List<IMethodSymbol> constructors) =>
        targetMembers.Any(m => m.Name == name)
        || constructors.Any(c => c.Parameters.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)));

    private void ReportMapTo(MapToMethod mapTo, string reason) =>
        Report(Diagnostics.InvalidMapTo, mapTo.Location, mapTo.Target, mapTo.Method.Name, reason);

    private void ValidateMapTo(ITypeSymbol source, List<TargetMember> targetMembers, List<IMethodSymbol> constructors, bool isStatic)
    {
        foreach (var mapTo in _mapTo.Where(m => Accepts(m, source) && IsTargetMember(m.Target, targetMembers, constructors)))
        {
            mapTo.Used = true;

            if (isStatic && !mapTo.Method.IsStatic)
                ReportMapTo(mapTo, "it must be static, because it's needed by a static mapping");
            else if (FindMapTo(mapTo.Target, source, isStatic, StringComparison.Ordinal, out var ambiguous) is { } chosen
                     && ambiguous && chosen != mapTo)
                ReportMapTo(mapTo, $"'{chosen.Method.Name}' also maps that member from '{Display(source)}'");
        }
    }

    /// <summary>Whether a source object can be passed to the method as it is (the same type, a base type or an interface).</summary>
    private bool Accepts(MapToMethod mapTo, ITypeSymbol source)
    {
        var conversion = Compilation.ClassifyConversion(source, mapTo.Method.Parameters[0].Type);
        return conversion.IsIdentity || (conversion.IsImplicit && (conversion.IsReference || conversion.IsBoxing));
    }

    /// <summary>The [MapTo] method for a target member, preferring the one whose parameter is closest to the source type.</summary>
    private MapToMethod? FindMapTo(string targetName, ITypeSymbol source, bool isStatic, StringComparison comparison, out bool ambiguous)
    {
        var matches = _mapTo
            .Where(m => string.Equals(m.Target, targetName, comparison) && (!isStatic || m.Method.IsStatic) && Accepts(m, source))
            .ToList();

        var best = matches.FirstOrDefault(m => matches.All(other => other == m
            || (Accepts(other, m.Method.Parameters[0].Type) && !Same(other.Method.Parameters[0].Type, m.Method.Parameters[0].Type))));

        ambiguous = best is null && matches.Count > 0;
        return best ?? matches.FirstOrDefault();
    }

    private void ValidateConfig(MappingConfig config, ITypeSymbol source, ITypeSymbol target,
        List<TargetMember> targetMembers, List<IMethodSymbol> constructors)
    {
        bool IsTarget(string name) => IsTargetMember(name, targetMembers, constructors);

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

    /// <summary>
    /// Finds where a target member's value comes from, in priority order: [MapPropertyFromSource],
    /// [MapProperty], a [MapTo] method, a same-named source member, then a flattened path (AddressStreet -> Address.Street).
    /// </summary>
    private ValueSource? ResolveValue(string targetName, ITypeSymbol sourceType, Dictionary<string, SourceMember> sourceMembers,
        MappingConfig config, bool isStatic, bool ignoreCase)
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

        if (FindMapTo(targetName, sourceType, isStatic, comparison, out _) is { } mapTo)
            return new ValueSource(Array.Empty<SourceMember>(), null, mapTo.Location, mapTo.Method);

        var member = FindMember(sourceMembers, targetName, comparison);
        if (member is not null)
            return new ValueSource(new[] { member }, null, null);

        var flattened = TryFlatten(sourceMembers, targetName, comparison);
        return flattened is null ? null : new ValueSource(flattened, null, null);
    }

    private bool IsPartial(INamedTypeSymbol type) =>
        type.DeclaringSyntaxReferences.Any(r =>
            r.GetSyntax(CancellationToken) is TypeDeclarationSyntax declaration
            && declaration.Modifiers.Any(SyntaxKind.PartialKeyword));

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

    private MapperResult Result(string hintName, string? source) => new(hintName, source, ReportedDiagnostics);

    /// <summary>A private generated method: an auto-mapped nested pair, or a declared method's reference-tracking core.</summary>
    /// <param name="IsUpdate">Assigns to an existing target passed in, rather than creating one.</param>
    private sealed record MappingMethod(string Name, ITypeSymbol Source, ITypeSymbol Target, bool IsStatic, Location? Origin, MappingConfig Config,
        bool IsUpdate = false);

    /// <summary>
    /// Where a target value comes from: a member path (empty = the whole source), optionally through a Use method
    /// (found by name) or a [MapTo] method.
    /// </summary>
    private sealed record ValueSource(IReadOnlyList<SourceMember> Path, string? Use, Location? Location, IMethodSymbol? Method = null);

    private sealed class MapToMethod
    {
        public MapToMethod(IMethodSymbol method, string target, Location? location)
        {
            Method = method;
            Target = target;
            Location = location;
        }

        public IMethodSymbol Method { get; }
        public string Target { get; }
        public Location? Location { get; }

        /// <summary>Whether any mapping has this source and target member.</summary>
        public bool Used { get; set; }
    }

    private sealed record PropertyMapping(string Source, string Target, string? Use, Location? Location);

    private sealed record SourceMapping(string Target, string? Use, Location? Location);

    private sealed record IgnoredTarget(string Target, Location? Location);

    private sealed class MappingConfig
    {
        public static readonly MappingConfig Empty = new();

        public List<PropertyMapping> Mappings { get; } = new();

        public List<SourceMapping> FromSource { get; } = new();

        public List<IgnoredTarget> Ignored { get; } = new();

        public bool IsEmpty => Mappings.Count == 0 && FromSource.Count == 0 && Ignored.Count == 0;

        public bool IsIgnored(string target) => Ignored.Any(i => i.Target == target);

        public bool HasExplicitMapping(string target) =>
            Mappings.Any(m => m.Target == target) || FromSource.Any(m => m.Target == target);
    }
}
