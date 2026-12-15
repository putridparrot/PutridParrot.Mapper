using System.ComponentModel;

namespace PutridParrot.Mapper;

/// <summary>
/// The default <see cref="IMapper"/>. Stateless and thread-safe; typically registered as a singleton.
/// </summary>
public sealed class Mapper : IMapper
{
    private readonly MapperConfiguration _configuration;

    public Mapper(IConfigurationProvider configurationProvider)
    {
        _configuration = configurationProvider as MapperConfiguration
                         ?? throw new ArgumentException($"Expected a {nameof(MapperConfiguration)}.", nameof(configurationProvider));
    }

    public IConfigurationProvider ConfigurationProvider => _configuration;

    [EditorBrowsable(EditorBrowsableState.Never)]
    public ResolutionContext CreateContext() => new(this, _configuration);

    public TDestination Map<TDestination>(object? source) =>
        source is null
            ? default!
            : (TDestination)_configuration.MapObject(source, source.GetType(), typeof(TDestination), null, CreateContext())!;

    public TDestination Map<TSource, TDestination>(TSource source) =>
        source is null
            ? default!
            : _configuration.Map<TSource, TDestination>(source, default, CreateContext());

    public TDestination Map<TSource, TDestination>(TSource source, TDestination destination) =>
        source is null
            ? destination
            : _configuration.Map(source, destination, CreateContext());

    public object? Map(object? source, Type sourceType, Type destinationType) =>
        source is null
            ? null
            : _configuration.MapObject(source, sourceType, destinationType, null, CreateContext());

    public IQueryable<TDestination> ProjectTo<TDestination>(IQueryable source) =>
        _configuration.Project<TDestination>(source);

    public object? Map(object? source, object? destination, Type sourceType, Type destinationType) =>
        source is null
            ? destination
            : _configuration.MapObject(source, sourceType, destinationType, destination, CreateContext());
}