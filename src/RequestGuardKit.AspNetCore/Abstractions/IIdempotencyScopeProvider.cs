using System.Security.Claims;
using Microsoft.AspNetCore.Http;

namespace RequestGuardKit.AspNetCore;

/// <summary>
/// Resolves an isolation scope (such as user ID or tenant ID) for an incoming
/// HTTP request so idempotency keys cannot collide or leak across callers.
/// </summary>
public interface IIdempotencyScopeProvider
{
    /// <summary>
    /// Returns a scope identifier for <paramref name="context"/>, or <c>null</c>
    /// if the request has no specific scope.
    /// </summary>
    ValueTask<string?> GetScopeAsync(HttpContext context, CancellationToken cancellationToken = default);
}

/// <summary>
/// Default scope provider that scopes keys by authenticated user ID
/// (<see cref="ClaimTypes.NameIdentifier"/> or <c>sub</c> claim) when present.
/// </summary>
public sealed class DefaultIdempotencyScopeProvider : IIdempotencyScopeProvider
{
    /// <inheritdoc/>
    public ValueTask<string?> GetScopeAsync(HttpContext context, CancellationToken cancellationToken = default)
    {
        var userId = context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? context.User.FindFirst("sub")?.Value;

        return ValueTask.FromResult(string.IsNullOrWhiteSpace(userId) ? null : $"user:{userId}");
    }
}
