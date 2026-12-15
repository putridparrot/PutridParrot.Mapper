using System.ComponentModel;

namespace PutridParrot.Mapper;

/// <summary>
/// Maps objects using the maps registered in a <see cref="MapperConfiguration"/>.
/// </summary>
public interface IMapper
{
    IConfigurationProvider ConfigurationProvider { get; }

    /// <summary>
    /// Maps <paramref name="source"/>, using its runtime type, to a new <typeparamref name="TDestination"/>.
    /// Returns default when <paramref name="source"/> is null.
    /// </summary>
    TDestination Map<TDestination>(object? source);

    /// <summary>
    /// Maps <paramref name="source"/> to a new <typeparamref name="TDestination"/>.
    /// Returns default when <paramref name="source"/> is null.
    /// </summary>
    TDestination Map<TSource, TDestination>(TSource source);

    /// <summary>
    /// Maps <paramref name="source"/> onto an existing <paramref name="destination"/> and returns it.
    /// </summary>
    TDestination Map<TSource, TDestination>(TSource source, TDestination destination);

    object? Map(object? source, Type sourceType, Type destinationType);

    object? Map(object? source, object? destination, Type sourceType, Type destinationType);

    /// <summary>
    /// Projects a query using the configured maps, so the query provider (e.g. Entity Framework)
    /// selects only the columns the destination needs.
    /// </summary>
    IQueryable<TDestination> ProjectTo<TDestination>(IQueryable source);

    /// <summary>Used by generated code.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    ResolutionContext CreateContext();
}