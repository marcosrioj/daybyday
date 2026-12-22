using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Common.Infrastructure.Storage.Memory;
using DayByDay.Common.Infrastructure.Storage.S3;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DayByDay.Common.Infrastructure.Storage.Extensions;

public static class ServiceCollectionExtensions
{
    // The installation's one object store. Without keys the host still starts and every file operation answers
    // storage_unavailable. A test replaces IObjectStore with a MemoryObjectStore.
    public static IServiceCollection AddObjectStorage(
        this IServiceCollection services,
        StorageOptions? options = null
    )
    {
        var resolved = options ?? StorageOptions.FromEnvironment();
        services.TryAddSingleton(resolved);
        services.TryAddSingleton<IObjectStore>(provider =>
            provider.GetRequiredService<StorageOptions>() is { Configured: true } settings
                ? new S3ObjectStore(settings)
                : new UnavailableObjectStore()
        );
        services.TryAddSingleton<IPrivateFiles>(provider => new ObjectPrivateFiles(
            provider.GetRequiredService<IObjectStore>(),
            provider.GetRequiredService<TimeProvider>()
        ));
        return services;
    }
}
