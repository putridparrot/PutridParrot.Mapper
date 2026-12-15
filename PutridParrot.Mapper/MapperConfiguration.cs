namespace PutridParrot.Mapper;

public interface IConfigurationProvider
{
    IMapper CreateMapper();

    /// <summary>
    /// Kept for AutoMapper compatibility. Unmapped members and impossible conversions are reported
    /// at compile time (PPM diagnostics), and maps are validated when the configuration is built,
    /// so there is nothing left to check here.
    /// </summary>
    void AssertConfigurationIsValid();
}

/// <summary>
/// The set of maps an <see cref="IMapper"/> uses, built from profiles and inline <c>CreateMap</c> calls.
/// Build it once and share it; it is immutable and thread-safe after construction.
/// </summary>
public sealed class MapperConfiguration : IConfigurationProvider
{
    private readonly Dictionary<(Type Source, Type Destination), TypeMap> _typeMaps = new();

    /// <summary>Maps whose source is an interface, by destination type.</summary>
    private readonly Dictionary<Type, List<TypeMap>> _interfaceMaps = new();

    public MapperConfiguration(Action<IMapperConfigurationExpression> configure)
        : this(new[] { configure ?? throw new ArgumentNullException(nameof(configure)) })
    {
    }

    /// <summary>Combines several configurations, as made by separate AddMapper calls.</summary>
    internal MapperConfiguration(IEnumerable<Action<IMapperConfigurationExpression>> configurations)
    {
        var profileTypes = new HashSet<Type>();

        foreach (var configure in configurations)
        {
            var expression = new MapperConfigurationExpression();
            configure(expression);
            AddTypeMaps(expression);

            var profiles = expression.GetProfiles().ToList();
            foreach (var (profile, interchangeable) in profiles)
            {
                if (!interchangeable || !profileTypes.Contains(profile.GetType()))
                    AddTypeMaps(profile);
            }

            // Only after the loop: adding a profile twice in one configuration is still a mistake
            profileTypes.UnionWith(profiles.Select(p => p.Profile.GetType()));
        }
    }

    public IMapper CreateMapper() => new Mapper(this);

    public void AssertConfigurationIsValid()
    {
    }

    private void AddTypeMaps(Profile profile)
    {
        foreach (var typeMap in profile.TypeMaps)
        {
            typeMap.Validate();

            var key = (typeMap.SourceType, typeMap.DestinationType);
            if (_typeMaps.ContainsKey(key))
                throw new InvalidOperationException($"Duplicate map from {key.SourceType} to {key.DestinationType}; each pair may only be configured once.");

            _typeMaps.Add(key, typeMap);

            if (key.SourceType.IsInterface)
            {
                if (!_interfaceMaps.TryGetValue(key.DestinationType, out var maps))
                    _interfaceMaps.Add(key.DestinationType, maps = new List<TypeMap>());
                maps.Add(typeMap);
            }
        }
    }

    internal TDestination Map<TSource, TDestination>(TSource source, TDestination? destination, ResolutionContext context)
    {
        var runtimeType = source!.GetType();

        // A map for the runtime (more derived) type wins, so polymorphic members map fully
        if (runtimeType != typeof(TSource) && TryFind(runtimeType, typeof(TDestination), out var derivedMap))
            return (TDestination)derivedMap.MapObject(source, destination, context)!;

        if (_typeMaps.TryGetValue((typeof(TSource), typeof(TDestination)), out var typeMap))
            return ((TypeMap<TSource, TDestination>)typeMap).Map(source, destination, context);

        if (TryFind(runtimeType, typeof(TDestination), out var baseMap))
            return (TDestination)baseMap.MapObject(source, destination, context)!;

        if (source is TDestination unchanged)
            return unchanged;

        // As AutoMapper: anything maps to string, unless a map says otherwise
        if (typeof(TDestination) == typeof(string))
            return (TDestination)(object)source.ToString()!;

        throw MissingMap(runtimeType, typeof(TDestination));
    }

    internal object? MapObject(object source, Type sourceType, Type destinationType, object? destination, ResolutionContext context)
    {
        var runtimeType = source.GetType();

        if (runtimeType != sourceType && TryFind(runtimeType, destinationType, out var derivedMap))
            return derivedMap.MapObject(source, destination, context);

        if (TryFind(sourceType, destinationType, out var typeMap))
            return typeMap.MapObject(source, destination, context);

        if (destinationType.IsInstanceOfType(source))
            return source;

        if (destinationType == typeof(string))
            return source.ToString();

        throw MissingMap(runtimeType, destinationType);
    }

    internal IQueryable<TDestination> Project<TDestination>(IQueryable source)
    {
        if (source is null)
            throw new ArgumentNullException(nameof(source));

        var typeMap = FindTypeMap(source.ElementType, typeof(TDestination))
                      ?? throw MissingMap(source.ElementType, typeof(TDestination));

        return (IQueryable<TDestination>)typeMap.Project(source, this);
    }

    internal TypeMap<TSource, TDestination>? FindExact<TSource, TDestination>() =>
        _typeMaps.TryGetValue((typeof(TSource), typeof(TDestination)), out var typeMap)
            ? (TypeMap<TSource, TDestination>)typeMap
            : null;

    internal TypeMap? FindTypeMap(Type sourceType, Type destinationType) =>
        TryFind(sourceType, destinationType, out var typeMap) ? typeMap : null;

    internal T MapOrAssign<T>(T source, ResolutionContext context) =>
        TryFind(source!.GetType(), typeof(T), out var typeMap)
            ? (T)typeMap.MapObject(source, null, context)!
            : source;

    private bool TryFind(Type sourceType, Type destinationType, out TypeMap typeMap)
    {
        for (var type = sourceType; type is not null; type = type.BaseType)
        {
            if (_typeMaps.TryGetValue((type, destinationType), out typeMap!))
                return true;
        }

        // Then a map from an interface the source implements, when one is the most specific
        var interfaceMaps = FindInterfaceMaps(sourceType, destinationType);
        typeMap = interfaceMaps.Count == 1 ? interfaceMaps[0] : null!;
        return interfaceMaps.Count == 1;
    }

    /// <summary>
    /// The maps from interfaces that <paramref name="sourceType"/> implements, without those from interfaces
    /// that another match extends. More than one result means the choice is ambiguous.
    /// </summary>
    private IReadOnlyList<TypeMap> FindInterfaceMaps(Type sourceType, Type destinationType)
    {
        if (!_interfaceMaps.TryGetValue(destinationType, out var candidates))
            return Array.Empty<TypeMap>();

        var matches = candidates.FindAll(m => m.SourceType.IsAssignableFrom(sourceType));
        return matches.Count <= 1
            ? matches
            : matches.FindAll(m => !matches.Exists(other => other != m && m.SourceType.IsAssignableFrom(other.SourceType)));
    }

    private MappingException MissingMap(Type sourceType, Type destinationType)
    {
        var message = $"Missing map from {sourceType} to {destinationType}. " +
                      $"Create it with CreateMap<{sourceType.Name}, {destinationType.Name}>() in a Profile or the MapperConfiguration.";

        var ambiguous = FindInterfaceMaps(sourceType, destinationType);
        if (ambiguous.Count > 1)
        {
            message += $" The maps from {string.Join(" and ", ambiguous.Select(m => m.SourceType))} both apply, " +
                       "and neither interface is more specific.";
        }

        if (destinationType != typeof(string) && typeof(System.Collections.IEnumerable).IsAssignableFrom(destinationType))
        {
            message += " Collections are mapped by generated code when the source's static type is a collection at the " +
                       "Map call site (for example pass List<T> or IEnumerable<T>, not object).";
        }

        return new MappingException(message, sourceType, destinationType);
    }
}

public sealed class MappingException : Exception
{
    public MappingException(string message, Type sourceType, Type destinationType)
        : base(message)
    {
        SourceType = sourceType;
        DestinationType = destinationType;
    }

    public Type SourceType { get; }
    public Type DestinationType { get; }
}