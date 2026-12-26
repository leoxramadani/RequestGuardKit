using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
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
    public static IServiceCollection AddIdempotency(
        this IServiceCollection services,
        Action<IdempotencyOptions>? configure = null)
    {
        var optionsBuilder = services.AddOptions<IdempotencyOptions>();
        if (configure is not null)
            optionsBuilder.Configure(configure);

        optionsBuilder
            .Validate(o => !string.IsNullOrWhiteSpace(o.HeaderName), "HeaderName must not be empty.")
            .Validate(o => o.DefaultExpiration > TimeSpan.Zero, "DefaultExpiration must be positive.")
            .Validate(o => o.LockTimeout > TimeSpan.Zero, "LockTimeout must be positive.")
            .Validate(o => o.MaxKeyLength > 0, "MaxKeyLength must be positive.")
            .Validate(o => o.MaxResponseBodyBytes > 0, "MaxResponseBodyBytes must be positive.")
            .ValidateOnStart();

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IRequestFingerprintProvider, Sha256RequestFingerprintProvider>();
        services.TryAddSingleton<IIdempotencyScopeProvider, DefaultIdempotencyScopeProvider>();
        services.TryAddSingleton<IIdempotencyStore, InMemoryIdempotencyStore>();
        services.TryAddSingleton<IdempotencyExecutor>();
        services.TryAddEnumerable(ServiceDescriptor.Transient<IApiDescriptionProvider, IdempotencyApiDescriptionProvider>());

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
