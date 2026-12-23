using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace RequestGuardKit.AspNetCore;

/// <summary>
/// Extension methods for attaching <see cref="IdempotentAttribute"/> metadata
/// to minimal-API endpoints and route groups.
/// </summary>
public static class IdempotencyRouteBuilderExtensions
{
    /// <summary>
    /// Marks a minimal-API endpoint as idempotent.
    /// </summary>
    public static RouteHandlerBuilder RequireIdempotency(this RouteHandlerBuilder builder)
        => builder.WithMetadata(new IdempotentAttribute());

    /// <summary>
    /// Marks a minimal-API endpoint as idempotent with per-endpoint overrides.
    /// </summary>
    public static RouteHandlerBuilder RequireIdempotency(
        this RouteHandlerBuilder builder,
        Action<IdempotentAttribute> configure)
    {
        var attribute = new IdempotentAttribute();
        configure(attribute);
        return builder.WithMetadata(attribute);
    }

    /// <summary>
    /// Marks all endpoints in a minimal-API route group as idempotent.
    /// </summary>
    public static RouteGroupBuilder RequireIdempotency(this RouteGroupBuilder builder)
        => builder.WithMetadata(new IdempotentAttribute());

    /// <summary>
    /// Marks all endpoints in a minimal-API route group as idempotent with per-endpoint overrides.
    /// </summary>
    public static RouteGroupBuilder RequireIdempotency(
        this RouteGroupBuilder builder,
        Action<IdempotentAttribute> configure)
    {
        var attribute = new IdempotentAttribute();
        configure(attribute);
        return builder.WithMetadata(attribute);
    }
}
