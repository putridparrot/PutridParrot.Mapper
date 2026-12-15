using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace PutridParrot.Mapper;

public interface IProfileExpression
{
    /// <summary>
    /// Declares a map. The call is replaced at compile time by the source generator, which reads the
    /// fluent chain that follows (ForMember, ReverseMap, ...) and generates the mapping code.
    /// </summary>
    IMappingExpression<TSource, TDestination> CreateMap<TSource, TDestination>();

    /// <summary>Used by generated code.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    IMappingExpression<TSource, TDestination> CreateGeneratedMap<TSource, TDestination>(GeneratedMap<TSource, TDestination> generatedMap);
}

public interface IMapperConfigurationExpression : IProfileExpression
{
    void AddProfile(Profile profile);

    void AddProfile<TProfile>() where TProfile : Profile, new();

    void AddProfiles(IEnumerable<Profile> profiles);

    /// <summary>Adds every non-abstract <see cref="Profile"/> with a parameterless constructor in the assemblies.</summary>
    [RequiresUnreferencedCode("Scans assemblies for Profile types. Use AddProfile<T>() in trimmed or Native AOT applications.")]
    void AddMaps(params Assembly[] assemblies);

    /// <summary>Adds every <see cref="Profile"/> in the assemblies containing the given types.</summary>
    [RequiresUnreferencedCode("Scans assemblies for Profile types. Use AddProfile<T>() in trimmed or Native AOT applications.")]
    void AddMaps(params Type[] assemblyMarkerTypes);
}

/// <summary>
/// Groups related maps. Declare maps in the constructor:
/// <code>
/// public class OrderProfile : Profile
/// {
///     public OrderProfile()
///     {
///         CreateMap&lt;Order, OrderDto&gt;()
///             .ForMember(d => d.Total, o => o.MapFrom(s => s.Lines.Sum(l => l.Amount)));
///     }
/// }
/// </code>
/// </summary>
public abstract class Profile : IProfileExpression
{
    private readonly List<TypeMap> _typeMaps = new();

    internal IReadOnlyList<TypeMap> TypeMaps => _typeMaps;

    public IMappingExpression<TSource, TDestination> CreateMap<TSource, TDestination>() =>
        throw new InvalidOperationException(
            $"CreateMap<{typeof(TSource).Name}, {typeof(TDestination).Name}>() was not replaced by the PutridParrot.Mapper " +
            "source generator. Make sure this project references the PutridParrot.Mapper package (which enables the generator " +
            "and adds 'PutridParrot.Mapper.Generated' to InterceptorsNamespaces) and builds with the .NET 9.0.200 SDK or later. " +
            "Open generic maps (CreateMap(typeof(...), typeof(...))) are not supported.");

    IMappingExpression<TSource, TDestination> IProfileExpression.CreateGeneratedMap<TSource, TDestination>(GeneratedMap<TSource, TDestination> generatedMap)
    {
        var typeMap = new TypeMap<TSource, TDestination>(generatedMap, this);
        _typeMaps.Add(typeMap);
        return typeMap;
    }

    internal void Add(TypeMap typeMap) => _typeMaps.Add(typeMap);
}

internal sealed class MapperConfigurationExpression : Profile, IMapperConfigurationExpression
{
    private readonly List<Profile> _profiles = new();

    public IReadOnlyList<Profile> Profiles => _profiles;

    public void AddProfile(Profile profile) =>
        _profiles.Add(profile ?? throw new ArgumentNullException(nameof(profile)));

    public void AddProfile<TProfile>() where TProfile : Profile, new() => AddProfile(new TProfile());

    public void AddProfiles(IEnumerable<Profile> profiles)
    {
        foreach (var profile in profiles)
            AddProfile(profile);
    }

    [RequiresUnreferencedCode("Scans assemblies for Profile types. Use AddProfile<T>() in trimmed or Native AOT applications.")]
    public void AddMaps(params Assembly[] assemblies)
    {
        var profileTypes = assemblies
            .Distinct()
            .SelectMany(GetLoadableTypes)
            .Where(t => typeof(Profile).IsAssignableFrom(t)
                        && !t.IsAbstract
                        && !t.IsGenericTypeDefinition
                        && t.GetConstructor(Type.EmptyTypes) is not null);

        foreach (var type in profileTypes)
            AddProfile((Profile)Activator.CreateInstance(type)!);
    }

    [RequiresUnreferencedCode("Scans assemblies for Profile types. Use AddProfile<T>() in trimmed or Native AOT applications.")]
    public void AddMaps(params Type[] assemblyMarkerTypes) =>
        AddMaps(assemblyMarkerTypes.Select(t => t.Assembly).ToArray());

    [RequiresUnreferencedCode("Enumerates assembly types.")]
    private static IEnumerable<Type> GetLoadableTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            return ex.Types.Where(t => t is not null)!;
        }
    }
}