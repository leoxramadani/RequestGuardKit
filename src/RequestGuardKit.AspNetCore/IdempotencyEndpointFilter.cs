using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RequestGuardKit.Core;

namespace RequestGuardKit.AspNetCore;

/// <summary>
/// An ASP.NET Core endpoint filter that applies idempotency logic to a
/// specific endpoint, using the same semantics as <see cref="IdempotencyMiddleware"/>
/// but scoped to individual route handlers.
/// </summary>
public sealed class IdempotencyEndpointFilter(
    IIdempotencyStore store,
    IRequestFingerprintProvider fingerprint,
    IOptions<IdempotencyOptions> options,
    ILogger<IdempotencyEndpointFilter> logger) : IEndpointFilter
{
    private readonly IIdempotencyStore _store = store;
    private readonly IRequestFingerprintProvider _fingerprint = fingerprint;
    private readonly IOptions<IdempotencyOptions> _options = options;
    private readonly ILogger<IdempotencyEndpointFilter> _logger = logger;

    /// <summary>
    /// Invokes the endpoint filter, applying idempotency logic based on the presence of an
    /// </summary>
    /// <param name="context"></param>
    /// <param name="next"></param>
    /// <returns></returns>
    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        var httpContext = context.HttpContext;
        var options = _options.Value;

        if (!httpContext.Request.Headers.TryGetValue(options.HeaderName, out var keyValues)
            || string.IsNullOrWhiteSpace(keyValues))
        {
            // No idempotency key — pass through
            return await next(context);
        }

        var key = keyValues.ToString().Trim();
        httpContext.Request.EnableBuffering();

        var fp = await _fingerprint.ComputeAsync(
            httpContext.Request.Method,
            httpContext.Request.Path,
            httpContext.Request.Body,
            httpContext.RequestAborted);

        httpContext.Request.Body.Position = 0;

        var lockToken = Guid.NewGuid().ToString("N");
        var record = new IdempotencyRecord
        {
            Key = key,
            Fingerprint = fp,
            LockToken = lockToken,
            ExpiresAt = DateTimeOffset.UtcNow.Add(options.DefaultExpiration)
        };

        var (result, existing) = await _store.TryAcquireAsync(record, httpContext.RequestAborted);

        switch (result)
        {
            case AcquireResult.Acquired:
                object? response;
                try
                {
                    response = await next(context);
                }
                catch
                {
                    await _store.ReleaseAsync(key, lockToken, CancellationToken.None);
                    throw;
                }

                // We can't capture raw bytes in a filter easily — store a marker
                // that lets the middleware layer replay if it's also in the pipeline.
                // The filter pattern is best used without the middleware layer.
                // Store the response object for future replay if it's IResult.
                if (response is IResult)
                {
                    // For minimal APIs, we store a signal; full replay needs middleware.
                    await _store.CompleteAsync(key, lockToken, new CachedResponse
                    {
                        StatusCode = httpContext.Response.StatusCode == 0 ? 200 : httpContext.Response.StatusCode,
                        Body = []
                    }, CancellationToken.None);
                }

                return response;

            case AcquireResult.Completed:
                _logger.LogDebug("Replaying cached response for key {Key}.", key);
                httpContext.Response.StatusCode = existing!.Response!.StatusCode;
                httpContext.Response.Headers["X-Idempotency-Replayed"] = "true";
                return Results.Bytes(
                    existing.Response.Body,
                    existing.Response.Headers.GetValueOrDefault("Content-Type", "application/json"));

            case AcquireResult.FingerprintMismatch:
                return Results.Problem(
                    title: "Idempotency key reused with a different payload.",
                    statusCode: options.FingerprintMismatchStatusCode);

            case AcquireResult.Conflict:
                return Results.Problem(
                    title: "A request with this idempotency key is currently being processed.",
                    statusCode: options.ConflictStatusCode);

            default:
                return await next(context);
        }
    }
}
