using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace RequestGuardKit.AspNetCore;

/// <summary>
/// Extension methods for attaching <see cref="IdempotencyEndpointFilter"/> to
/// route builder conventions.
/// </summary>
public static class IdempotencyRouteBuilderExtensions
{
    /// <summary>
    /// Adds idempotency handling to a minimal-API endpoint or endpoint group.
    /// </summary>
    /// <example>
    /// <code>
    /// app.MapPost("/api/orders", CreateOrder).RequireIdempotency();
    /// </code>
    /// </example>
    public static RouteHandlerBuilder RequireIdempotency(this RouteHandlerBuilder builder)
    {
        builder.AddEndpointFilter<IdempotencyEndpointFilter>();
        return builder;
    }
    /// <summary>
    /// Adds idempotency handling to a minimal-API endpoint or endpoint group.
    /// </summary>
    /// <example>
    /// <code>
    /// app.MapGroup("/api/orders").RequireIdempotency();
    /// </code>
    /// </example>
    public static RouteGroupBuilder RequireIdempotency(this RouteGroupBuilder builder)
    {
        builder.AddEndpointFilter<IdempotencyEndpointFilter>();
        return builder;
    }
}
