using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PutridParrot.Mapper;

namespace Microsoft.Extensions.DependencyInjection;

public static class MapperServiceCollectionExtensions
{
    /// <summary>
    /// Registers a singleton <see cref="MapperConfiguration"/>, <see cref="IConfigurationProvider"/> and <see cref="IMapper"/>.
    /// Can be called more than once (for example by each module of an application): the maps are combined into one
    /// configuration, and a profile that several calls add by type or by scanning is only used once.
    /// </summary>
    public static IServiceCollection AddMapper(this IServiceCollection services, Action<IMapperConfigurationExpression> configure)
    {
        if (configure is null)
            throw new ArgumentNullException(nameof(configure));

        services.AddSingleton(new MapperRegistration(configure));
        services.TryAddSingleton(sp => new MapperConfiguration(sp.GetServices<MapperRegistration>().Select(r => r.Configure)));
        services.TryAddSingleton<IConfigurationProvider>(sp => sp.GetRequiredService<MapperConfiguration>());
        services.TryAddSingleton<IMapper>(sp => new PutridParrot.Mapper.Mapper(sp.GetRequiredService<MapperConfiguration>()));
        return services;
    }

    /// <summary>
    /// Registers the mapper with every <see cref="Profile"/> found in the assemblies containing the given types.
    /// </summary>
    [RequiresUnreferencedCode("Scans assemblies for Profile types. Use AddMapper(cfg => cfg.AddProfile<T>()) in trimmed or Native AOT applications.")]
    public static IServiceCollection AddMapper(this IServiceCollection services, params Type[] profileAssemblyMarkerTypes) =>
        services.AddMapper(cfg => cfg.AddMaps(profileAssemblyMarkerTypes));

    [RequiresUnreferencedCode("Scans assemblies for Profile types. Use AddMapper(cfg => cfg.AddProfile<T>()) in trimmed or Native AOT applications.")]
    public static IServiceCollection AddMapper(this IServiceCollection services, Action<IMapperConfigurationExpression> configure,
        params Type[] profileAssemblyMarkerTypes) =>
        services.AddMapper(cfg =>
        {
            configure(cfg);
            cfg.AddMaps(profileAssemblyMarkerTypes);
        });

    /// <summary>The configuration from one AddMapper call.</summary>
    private sealed class MapperRegistration
    {
        public MapperRegistration(Action<IMapperConfigurationExpression> configure) => Configure = configure;

        public Action<IMapperConfigurationExpression> Configure { get; }
    }
}