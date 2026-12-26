using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RequestGuardKit.Core;
using StackExchange.Redis;

namespace RequestGuardKit.Redis;

/// <summary>
/// Extension methods that register the Redis idempotency store.
/// </summary>
public static class RedisIdempotencyExtensions
{
    /// <summary>
    /// Replaces the default <see cref="IIdempotencyStore"/> registration with
    /// <see cref="RedisIdempotencyStore"/>.
    /// </summary>
    public static IServiceCollection AddIdempotencyRedis(
        this IServiceCollection services,
        string connectionString,
        string keyPrefix = "rgk:idempotency:")
    {
        services.TryAddSingleton<IConnectionMultiplexer>(
            _ => ConnectionMultiplexer.Connect(connectionString));

        services.Replace(ServiceDescriptor.Singleton<IIdempotencyStore>(sp =>
            new RedisIdempotencyStore(
                sp.GetRequiredService<IConnectionMultiplexer>(),
                keyPrefix,
                sp.GetService<TimeProvider>())));

        return services;
    }

    /// <summary>
    /// Replaces the default <see cref="IIdempotencyStore"/> registration with
    /// <see cref="RedisIdempotencyStore"/> using <see cref="ConfigurationOptions"/>.
    /// </summary>
    public static IServiceCollection AddIdempotencyRedis(
        this IServiceCollection services,
        ConfigurationOptions configurationOptions,
        string keyPrefix = "rgk:idempotency:")
    {
        services.TryAddSingleton<IConnectionMultiplexer>(
            _ => ConnectionMultiplexer.Connect(configurationOptions));

        services.Replace(ServiceDescriptor.Singleton<IIdempotencyStore>(sp =>
            new RedisIdempotencyStore(
                sp.GetRequiredService<IConnectionMultiplexer>(),
                keyPrefix,
                sp.GetService<TimeProvider>())));

        return services;
    }

    /// <summary>
    /// Replaces the default <see cref="IIdempotencyStore"/> registration with
    /// <see cref="RedisIdempotencyStore"/> using an existing
    /// <see cref="IConnectionMultiplexer"/> that is already registered in DI.
    /// </summary>
    public static IServiceCollection AddIdempotencyRedis(
        this IServiceCollection services,
        string keyPrefix = "rgk:idempotency:")
    {
        services.Replace(ServiceDescriptor.Singleton<IIdempotencyStore>(sp =>
            new RedisIdempotencyStore(
                sp.GetRequiredService<IConnectionMultiplexer>(),
                keyPrefix,
                sp.GetService<TimeProvider>())));

        return services;
    }
}
