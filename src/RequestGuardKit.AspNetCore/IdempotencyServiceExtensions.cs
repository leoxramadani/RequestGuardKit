using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using RequestGuardKit.Core;

namespace RequestGuardKit.AspNetCore;

/// <summary>
/// Extension methods that register RequestGuardKit services and middleware.
/// </summary>
public static class IdempotencyServiceExtensions
{
    /// <summary>
    /// Registers core idempotency services using the in-memory store.
    /// Call <c>AddIdempotencyRedis</c> or <c>AddIdempotencySqlServer</c> afterwards
    /// to replace the in-memory store with a production-grade provider.
    /// </summary>
    /// <example>
    /// <code>
    /// builder.Services.AddIdempotency(options =>
    /// {
    ///     options.HeaderName       = "Idempotency-Key";
    ///     options.DefaultExpiration = TimeSpan.FromHours(24);
    ///     options.OnConflict       = ConflictBehavior.WaitAndRetry;
    /// });
    /// </code>
    /// </example>
    public static IServiceCollection AddIdempotency(
        this IServiceCollection services,
        Action<IdempotencyOptions>? configure = null)
    {
        if (configure is not null)
            services.Configure(configure);
        else
            services.TryAddSingleton(Options.Create(new IdempotencyOptions()));

        // Default implementations (can be overridden by provider packages)
        services.TryAddSingleton<IRequestFingerprintProvider, Sha256RequestFingerprintProvider>();
        services.TryAddSingleton<IIdempotencyStore, InMemoryIdempotencyStore>();

        return services;
    }

    /// <summary>
    /// Registers the <see cref="IdempotencyMiddleware"/> in the pipeline.
    /// Must be called after <c>UseRouting</c> and before <c>UseEndpoints</c> /
    /// <c>MapControllers</c>.
    /// </summary>
    public static IApplicationBuilder UseIdempotency(this IApplicationBuilder app)
        => app.UseMiddleware<IdempotencyMiddleware>();
}
