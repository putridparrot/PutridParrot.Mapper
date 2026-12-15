using System.ComponentModel;
using System.Linq.Expressions;

namespace PutridParrot.Mapper;

/// <summary>
/// A generated mapping function: maps <paramref name="source"/> onto <paramref name="destination"/>,
/// or onto a new instance when it is null, and returns the result.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public delegate TDestination MapFunction<TSource, TDestination>(
    TSource source, TDestination? destination, ResolutionContext context, TypeMap<TSource, TDestination> typeMap);

/// <summary>
/// What the generator produced for one CreateMap call. Used by generated code.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class GeneratedMap<TSource, TDestination>
{
    /// <param name="function">The in-memory mapping function.</param>
    /// <param name="configuredMembers">Members configured with ForMember in the analyzed chain.</param>
    /// <param name="preserveReferences">Whether PreserveReferences() was in the analyzed chain.</param>
    /// <param name="createState">Resolves the configuration delegates the function uses, once per configuration.</param>
    /// <param name="projection">The ProjectTo expression; nested maps appear as <see cref="ProjectionMarker"/> calls.</param>
    /// <param name="unprojectable">Why parts of the map can't be projected (ProjectTo throws listing them).</param>
    /// <param name="reverse">The ReverseMap() map, when the chain has one.</param>
    public GeneratedMap(
        MapFunction<TSource, TDestination> function,
        string[] configuredMembers,
        bool preserveReferences,
        Func<TypeMap<TSource, TDestination>, object>? createState,
        Expression<Func<TSource, TDestination>>? projection,
        string[] unprojectable,
        GeneratedMap<TDestination, TSource>? reverse)
    {
        Function = function;
        ConfiguredMembers = new HashSet<string>(configuredMembers, StringComparer.Ordinal);
        PreserveReferences = preserveReferences;
        CreateState = createState;
        Projection = projection;
        Unprojectable = unprojectable;
        Reverse = reverse;
    }

    internal MapFunction<TSource, TDestination> Function { get; }
    internal HashSet<string> ConfiguredMembers { get; }
    internal bool PreserveReferences { get; }
    internal Func<TypeMap<TSource, TDestination>, object>? CreateState { get; }
    internal Expression<Func<TSource, TDestination>>? Projection { get; }
    internal string[] Unprojectable { get; }
    internal GeneratedMap<TDestination, TSource>? Reverse { get; }
}

public abstract class TypeMap
{
    private protected TypeMap(Type sourceType, Type destinationType)
    {
        SourceType = sourceType;
        DestinationType = destinationType;
    }

    public Type SourceType { get; }
    public Type DestinationType { get; }

    internal abstract object? MapObject(object source, object? destination, ResolutionContext context);

    internal abstract void Validate();

    /// <summary>The generated projection, before nested maps are expanded.</summary>
    internal abstract LambdaExpression GetGeneratedProjection();

    internal abstract IQueryable Project(IQueryable source, MapperConfiguration configuration);
}

/// <summary>
/// Runtime state of one map: the delegates supplied through the fluent configuration, consumed by the
/// generated mapping function. Members marked EditorBrowsable(Never) are for generated code.
/// </summary>
public sealed class TypeMap<TSource, TDestination> : TypeMap, IMappingExpression<TSource, TDestination>
{
    private readonly GeneratedMap<TSource, TDestination> _generated;
    private readonly Profile _profile;
    private readonly Dictionary<string, MemberOptions> _members = new(StringComparer.Ordinal);
    private List<Action<TSource, TDestination, ResolutionContext>>? _beforeMaps;
    private List<Action<TSource, TDestination, ResolutionContext>>? _afterMaps;
    private TypeMap<TDestination, TSource>? _reverse;
    private Expression<Func<TSource, TDestination>>? _expandedProjection;
    private bool _preserveReferences;

    internal TypeMap(GeneratedMap<TSource, TDestination> generated, Profile profile)
        : base(typeof(TSource), typeof(TDestination))
    {
        _generated = generated;
        _profile = profile;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    public Func<TSource, ResolutionContext, TDestination>? Constructor { get; private set; }

    [EditorBrowsable(EditorBrowsableState.Never)]
    public Func<TSource, TDestination?, ResolutionContext, TDestination>? Converter { get; private set; }

    /// <summary>The generated code's typed view of the configuration delegates, created when the configuration is built.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public object? State { get; private set; }

    [EditorBrowsable(EditorBrowsableState.Never)]
    public TDelegate GetMapFrom<TDelegate>(string member) where TDelegate : Delegate =>
        GetDelegate<TDelegate>(member, Find(member)?.MapFrom, "MapFrom");

    [EditorBrowsable(EditorBrowsableState.Never)]
    public TDelegate GetCondition<TDelegate>(string member) where TDelegate : Delegate =>
        GetDelegate<TDelegate>(member, Find(member)?.Condition, "Condition");

    [EditorBrowsable(EditorBrowsableState.Never)]
    public TDelegate GetPreCondition<TDelegate>(string member) where TDelegate : Delegate =>
        GetDelegate<TDelegate>(member, Find(member)?.PreCondition, "PreCondition");

    [EditorBrowsable(EditorBrowsableState.Never)]
    public object? GetNullSubstitute(string member) => Find(member)?.NullSubstitute;

    [EditorBrowsable(EditorBrowsableState.Never)]
    public void RunBeforeMaps(TSource source, TDestination destination, ResolutionContext context)
    {
        if (_beforeMaps is null)
            return;
        foreach (var action in _beforeMaps)
            action(source, destination, context);
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    public void RunAfterMaps(TSource source, TDestination destination, ResolutionContext context)
    {
        if (_afterMaps is null)
            return;
        foreach (var action in _afterMaps)
            action(source, destination, context);
    }

    internal TDestination Map(TSource source, TDestination? destination, ResolutionContext context)
    {
        // Every nested map comes through here, so this bounds any recursion
        RecursionGuard.Check<TSource, TDestination>();
        return _generated.Function(source, destination, context, this);
    }

    internal override object? MapObject(object source, object? destination, ResolutionContext context) =>
        Map((TSource)source, (TDestination?)destination, context);

    internal override void Validate()
    {
        // The generated function only knows the configuration it could see in the CreateMap chain
        foreach (var member in _members.Keys)
        {
            if (!_generated.ConfiguredMembers.Contains(member))
                throw NotVisible($"ForMember({member})");
        }

        if (_preserveReferences && !_generated.PreserveReferences)
            throw NotVisible("PreserveReferences()");

        // Resolving the typed delegates now reports a mismatch when the configuration is built,
        // not part way through a Map call
        State = _generated.CreateState?.Invoke(this);
    }

    internal override LambdaExpression GetGeneratedProjection()
    {
        if (_generated.Projection is null || _generated.Unprojectable.Length > 0)
        {
            throw new MappingException(
                $"The map from {typeof(TSource)} to {typeof(TDestination)} can't be used by ProjectTo: " +
                string.Join("; ", _generated.Unprojectable) + ".",
                typeof(TSource), typeof(TDestination));
        }

        return _generated.Projection;
    }

    internal override IQueryable Project(IQueryable source, MapperConfiguration configuration)
    {
        // Built once per configuration; a benign race just builds it twice
        var projection = _expandedProjection ??= ProjectionExpander.Expand<TSource, TDestination>(this, configuration);
        return Queryable.Select((IQueryable<TSource>)source, projection);
    }

    private TDelegate GetDelegate<TDelegate>(string member, Delegate? value, string option) where TDelegate : Delegate =>
        value as TDelegate ?? throw new InvalidOperationException(
            $"{option} for {member} on the map from {typeof(TSource)} to {typeof(TDestination)} " +
            (value is null
                ? "was in the analyzed CreateMap chain but wasn't configured at runtime."
                : $"is a {value.GetType()} at runtime, but the generated code expects a {typeof(TDelegate)}.") +
            " Configure each map in one fluent chain on CreateMap.");

    private InvalidOperationException NotVisible(string configuration) =>
        new($"{configuration} on the map from {typeof(TSource)} to {typeof(TDestination)} was not visible to the source generator. " +
            $"Configure each map in one fluent chain on CreateMap (CreateMap<A, B>().ForMember(...)...), not through a variable or helper method.");

    private MemberOptions? Find(string member) => _members.TryGetValue(member, out var options) ? options : null;

    private MemberOptions GetOrAdd(string member)
    {
        if (!_members.TryGetValue(member, out var options))
        {
            options = new MemberOptions();
            _members.Add(member, options);
        }
        return options;
    }

    public IMappingExpression<TSource, TDestination> ForMember<TMember>(
        Expression<Func<TDestination, TMember>> destinationMember,
        Action<IMemberConfigurationExpression<TSource, TDestination, TMember>> memberOptions)
    {
        var body = destinationMember.Body is UnaryExpression { NodeType: ExpressionType.Convert } convert ? convert.Operand : destinationMember.Body;
        if (body is not MemberExpression { Expression: ParameterExpression } member)
            throw new ArgumentException("Expected a direct member access such as d => d.Name.", nameof(destinationMember));

        memberOptions(new MemberConfigurationExpression<TMember>(GetOrAdd(member.Member.Name)));
        return this;
    }

    public IMappingExpression<TSource, TDestination> ForMember(
        string destinationMemberName,
        Action<IMemberConfigurationExpression<TSource, TDestination, object>> memberOptions)
    {
        memberOptions(new MemberConfigurationExpression<object>(GetOrAdd(destinationMemberName)));
        return this;
    }

    public IMappingExpression<TDestination, TSource> ReverseMap()
    {
        if (_reverse is null)
        {
            var generated = _generated.Reverse ?? throw NotVisible("ReverseMap()");
            _reverse = new TypeMap<TDestination, TSource>(generated, _profile);
            _profile.Add(_reverse);
        }
        return _reverse;
    }

    public IMappingExpression<TSource, TDestination> ConstructUsing(Func<TSource, TDestination> constructor)
    {
        Constructor = (source, _) => constructor(source);
        return this;
    }

    public IMappingExpression<TSource, TDestination> ConstructUsing(Func<TSource, ResolutionContext, TDestination> constructor)
    {
        Constructor = constructor;
        return this;
    }

    public void ConvertUsing(Func<TSource, TDestination> converter) =>
        Converter = (source, _, _) => converter(source);

    public void ConvertUsing(Func<TSource, TDestination, TDestination> converter) =>
        Converter = (source, destination, _) => converter(source, destination!);

    public void ConvertUsing(Func<TSource, TDestination, ResolutionContext, TDestination> converter) =>
        Converter = (source, destination, context) => converter(source, destination!, context);

    public IMappingExpression<TSource, TDestination> BeforeMap(Action<TSource, TDestination> action) =>
        BeforeMap((source, destination, _) => action(source, destination));

    public IMappingExpression<TSource, TDestination> BeforeMap(Action<TSource, TDestination, ResolutionContext> action)
    {
        (_beforeMaps ??= new()).Add(action);
        return this;
    }

    public IMappingExpression<TSource, TDestination> AfterMap(Action<TSource, TDestination> action) =>
        AfterMap((source, destination, _) => action(source, destination));

    public IMappingExpression<TSource, TDestination> AfterMap(Action<TSource, TDestination, ResolutionContext> action)
    {
        (_afterMaps ??= new()).Add(action);
        return this;
    }

    public IMappingExpression<TSource, TDestination> PreserveReferences()
    {
        _preserveReferences = true;
        return this;
    }

    public IMappingExpression<TSource, TDestination> ValidateMemberList(MemberList memberList) => this;

    private sealed class MemberOptions
    {
        public Delegate? MapFrom;
        public Delegate? Condition;
        public Delegate? PreCondition;
        public object? NullSubstitute;
    }

    private sealed class MemberConfigurationExpression<TMember> : IMemberConfigurationExpression<TSource, TDestination, TMember>
    {
        private readonly MemberOptions _options;

        public MemberConfigurationExpression(MemberOptions options) => _options = options;

        public void MapFrom<TResult>(Func<TSource, TResult> mapFunction) => _options.MapFrom = mapFunction;

        public void MapFrom<TResult>(Func<TSource, TDestination, TResult> mapFunction) => _options.MapFrom = mapFunction;

        public void MapFrom<TResult>(Func<TSource, TDestination, TMember, ResolutionContext, TResult> mapFunction) => _options.MapFrom = mapFunction;

        // Resolved at compile time
        public void MapFrom(string sourceMembersPath) => _options.MapFrom = null;

        public void Ignore() => _options.MapFrom = null;

        public void Condition(Func<TSource, bool> condition) => _options.Condition = condition;

        public void Condition(Func<TSource, TDestination, bool> condition) => _options.Condition = condition;

        public void PreCondition(Func<TSource, bool> condition) => _options.PreCondition = condition;

        public void NullSubstitute(object? nullSubstitute) => _options.NullSubstitute = nullSubstitute;
    }
}