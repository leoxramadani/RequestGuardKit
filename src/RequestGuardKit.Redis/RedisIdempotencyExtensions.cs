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
    /// <param name="services">The DI service collection.</param>
    /// <param name="connectionString">
    /// A StackExchange.Redis connection string
    /// (e.g. <c>"localhost:6379"</c>).
    /// </param>
    /// <example>
    /// <code>
    /// builder.Services
    ///     .AddIdempotency(o => o.DefaultExpiration = TimeSpan.FromHours(24))
    ///     .AddIdempotencyRedis("localhost:6379");
    /// </code>
    /// </example>
    public static IServiceCollection AddIdempotencyRedis(
        this IServiceCollection services,
        string connectionString)
    {
        services.AddSingleton<IConnectionMultiplexer>(
            _ => ConnectionMultiplexer.Connect(connectionString));

        // Replace in-memory store that was registered by AddIdempotency()
        services.Replace(ServiceDescriptor.Singleton<IIdempotencyStore, RedisIdempotencyStore>());

        return services;
    }

    /// <summary>
    /// Replaces the default <see cref="IIdempotencyStore"/> registration with
    /// <see cref="RedisIdempotencyStore"/> using an existing
    /// <see cref="IConnectionMultiplexer"/> that is already registered in DI.
    /// </summary>
    public static IServiceCollection AddIdempotencyRedis(this IServiceCollection services)
    {
        services.Replace(ServiceDescriptor.Singleton<IIdempotencyStore, RedisIdempotencyStore>());
        return services;
    }
}
