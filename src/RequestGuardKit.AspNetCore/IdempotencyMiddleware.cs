using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using RequestGuardKit.Core;

namespace RequestGuardKit.AspNetCore;

/// <summary>
/// ASP.NET Core middleware that intercepts incoming requests and applies
/// idempotency logic via <see cref="IdempotencyExecutor"/>.
/// </summary>
public sealed class IdempotencyMiddleware(
    RequestDelegate next,
    IdempotencyExecutor executor,
    IOptions<IdempotencyOptions> options)
{
    private readonly RequestDelegate _next = next;
    private readonly IdempotencyExecutor _executor = executor;
    private readonly IdempotencyOptions _options = options.Value;

    /// <summary>
    /// Invokes the middleware, applying idempotency when <see cref="IdempotencyOptions.ApplyGlobally"/>
    /// is <c>true</c> or when the matched endpoint carries <see cref="IdempotentAttribute"/> metadata.
    /// </summary>
    public async Task InvokeAsync(
        HttpContext context,
        IIdempotencyStore store,
        IRequestFingerprintProvider fingerprintProvider,
        IIdempotencyScopeProvider scopeProvider)
    {
        var hasMetadata = context.GetEndpoint()?.Metadata.GetMetadata<IdempotentAttribute>() is not null;
        if (!_options.ApplyGlobally && !hasMetadata)
        {
            await _next(context);
            return;
        }

        await _executor.ExecuteAsync(context, _next, store, fingerprintProvider, scopeProvider);
    }
}
