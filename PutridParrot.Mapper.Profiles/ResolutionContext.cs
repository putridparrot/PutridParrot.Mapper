using System.ComponentModel;

namespace PutridParrot.Mapper;

/// <summary>
/// State for one top-level Map call, passed to generated code and to configuration delegates.
/// </summary>
public sealed class ResolutionContext
{
    private readonly MapperConfiguration _configuration;
    private ReferenceTracker? _references;
    private Dictionary<string, object>? _items;

    internal ResolutionContext(IMapper mapper, MapperConfiguration configuration)
    {
        Mapper = mapper;
        _configuration = configuration;
    }

    public IMapper Mapper { get; }

    /// <summary>Arbitrary values available to configuration delegates during this Map call.</summary>
    public IDictionary<string, object> Items => _items ??= new Dictionary<string, object>();

    /// <summary>Maps a nested member through the configured map for its types. Used by generated code.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public TDestination MapMember<TSource, TDestination>(TSource? source) =>
        source is null ? default! : _configuration.Map<TSource, TDestination>(source, default, this);

    /// <summary>
    /// As <see cref="MapMember{TSource, TDestination}(TSource)"/>, caching the map for the exact source type in
    /// <paramref name="cache"/> (a slot in the generated state, which is per configuration). Sources of a more
    /// derived runtime type still take the full lookup, so polymorphic maps behave the same. Used by generated code.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public TDestination MapMember<TSource, TDestination>(TSource? source, ref TypeMap<TSource, TDestination>? cache)
    {
        if (source is null)
            return default!;

        // typeof(TSource).IsValueType is a JIT-time constant, so structs never box for GetType()
        var exactType = typeof(TSource).IsValueType || source.GetType() == typeof(TSource);
        if (exactType)
        {
            if (cache is not null)
                return cache.Map(source, default, this);

            if (_configuration.FindExact<TSource, TDestination>() is { } typeMap)
            {
                cache = typeMap;
                return typeMap.Map(source, default, this);
            }
        }

        return _configuration.Map<TSource, TDestination>(source, default, this);
    }

    /// <summary>
    /// For a member whose source and destination types are the same: maps it if a map exists for the
    /// type (e.g. a deliberate deep copy), otherwise copies the reference. Used by generated code.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public T MapOrAssign<T>(T? source) =>
        source is null ? default! : _configuration.MapOrAssign(source, this);

    [EditorBrowsable(EditorBrowsableState.Never)]
    public bool TryGetMapped<TDestination>(object source, out TDestination destination) =>
        (_references ??= new ReferenceTracker()).TryGet(source, out destination);

    [EditorBrowsable(EditorBrowsableState.Never)]
    public void AddMapped<TDestination>(object source, TDestination destination) =>
        (_references ??= new ReferenceTracker()).Add(source, destination);
}