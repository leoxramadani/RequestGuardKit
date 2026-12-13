using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RequestGuardKit.Core;

namespace RequestGuardKit.AspNetCore;

/// <summary>
/// ASP.NET Core middleware that intercepts incoming requests and applies
/// idempotency logic when an <c>Idempotency-Key</c> header is present.
/// <para>
/// Requests without the header pass through unchanged.
/// </para>
/// </summary>
public sealed class IdempotencyMiddleware(
    RequestDelegate next,
    ILogger<IdempotencyMiddleware> logger,
    IOptions<IdempotencyOptions> options)
{
    private readonly RequestDelegate _next = next;
    private readonly ILogger<IdempotencyMiddleware> _logger = logger;
    private readonly IdempotencyOptions _options = options.Value;

    /// <summary>
    /// Invokes the middleware, applying idempotency logic based on the presence of an
    /// </summary>
    /// <param name="context"></param>
    /// <param name="store"></param>
    /// <param name="fingerprintProvider"></param>
    /// <returns></returns>
    public async Task InvokeAsync(
        HttpContext context,
        IIdempotencyStore store,
        IRequestFingerprintProvider fingerprintProvider)
    {
        // Only intercept methods that are non-idempotent by HTTP spec
        if (!IsInterceptableMethod(context.Request.Method))
        {
            await _next(context);
            return;
        }

        // Check for idempotency key header
        if (!context.Request.Headers.TryGetValue(_options.HeaderName, out var keyValues)
            || string.IsNullOrWhiteSpace(keyValues))
        {
            await _next(context);
            return;
        }

        var key = keyValues.ToString().Trim();
        _logger.LogDebug("Idempotency key received: {Key}", key);

        // Buffer the body so we can compute a fingerprint AND let the pipeline read it
        context.Request.EnableBuffering();

        var fingerprint = await fingerprintProvider.ComputeAsync(
            context.Request.Method,
            context.Request.Path,
            context.Request.Body,
            context.RequestAborted);

        // Rewind so downstream middleware can read the body
        context.Request.Body.Position = 0;

        var lockToken = Guid.NewGuid().ToString("N");
        var record = new IdempotencyRecord
        {
            Key = key,
            Fingerprint = fingerprint,
            LockToken = lockToken,
            ExpiresAt = DateTimeOffset.UtcNow.Add(_options.DefaultExpiration)
        };

        var (result, existing) = await store.TryAcquireAsync(record, context.RequestAborted);

        switch (result)
        {
            case AcquireResult.Acquired:
                await HandleAcquiredAsync(context, store, key, lockToken);
                break;

            case AcquireResult.Completed:
                await ReplayResponseAsync(context, existing!.Response!);
                break;

            case AcquireResult.FingerprintMismatch:
                _logger.LogWarning(
                    "Idempotency key {Key} reused with a different payload (fingerprint mismatch).", key);
                context.Response.StatusCode = _options.FingerprintMismatchStatusCode;
                await context.Response.WriteAsJsonAsync(new
                {
                    error = "idempotency_key_reused",
                    message = "The idempotency key was already used with a different request payload."
                });
                break;

            case AcquireResult.Conflict:
                await HandleConflictAsync(context, store, key, existing!, fingerprint);
                break;
        }
    }

    // -------------------------------------------------------------------------

    private async Task HandleAcquiredAsync(
        HttpContext context,
        IIdempotencyStore store,
        string key,
        string lockToken)
    {
        // Intercept the response so we can capture and store it
        var originalBody = context.Response.Body;
        using var buffer = new MemoryStream();
        context.Response.Body = buffer;

        try
        {
            await _next(context);
        }
        catch
        {
            // On unhandled exception: release lock so the client can retry
            await store.ReleaseAsync(key, lockToken, CancellationToken.None);
            throw;
        }
        finally
        {
            context.Response.Body = originalBody;
        }

        // Store the response
        buffer.Position = 0;
        var bodyBytes = buffer.ToArray();

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (headerKey, values) in context.Response.Headers)
        {
            if (!string.IsNullOrEmpty(values))
                headers[headerKey] = values.ToString();
        }

        var cached = new CachedResponse
        {
            StatusCode = context.Response.StatusCode,
            Headers = headers,
            Body = bodyBytes
        };

        await store.CompleteAsync(key, lockToken, cached, CancellationToken.None);

        // Write the buffered bytes back to the real response stream
        await originalBody.WriteAsync(bodyBytes);

        _logger.LogDebug("Idempotency key {Key} completed and response cached.", key);
    }

    private async Task HandleConflictAsync(
        HttpContext context,
        IIdempotencyStore store,
        string key,
        IdempotencyRecord existing,
        string fingerprint)
    {
        if (_options.OnConflict == ConflictBehavior.WaitAndRetry)
        {
            for (var attempt = 0; attempt < _options.ConflictMaxRetries; attempt++)
            {
                await Task.Delay(_options.ConflictRetryDelay, context.RequestAborted);

                var record = await store.GetAsync(key, context.RequestAborted);
                if (record?.State == IdempotencyKeyState.Completed)
                {
                    await ReplayResponseAsync(context, record.Response!);
                    return;
                }
            }
        }

        _logger.LogWarning("Idempotency conflict for key {Key}; returning {Code}.",
            key, _options.ConflictStatusCode);

        context.Response.StatusCode = _options.ConflictStatusCode;
        await context.Response.WriteAsJsonAsync(new
        {
            error = "idempotency_conflict",
            message = "A request with this idempotency key is currently being processed."
        });
    }

    private static async Task ReplayResponseAsync(HttpContext context, CachedResponse cached)
    {
        context.Response.StatusCode = cached.StatusCode;

        foreach (var (headerKey, value) in cached.Headers)
        {
            // Skip headers that ASP.NET manages automatically
            if (string.Equals(headerKey, "Transfer-Encoding", StringComparison.OrdinalIgnoreCase)
                || string.Equals(headerKey, "Content-Length", StringComparison.OrdinalIgnoreCase))
                continue;

            context.Response.Headers[headerKey] = value;
        }

        context.Response.Headers["X-Idempotency-Replayed"] = "true";
        await context.Response.Body.WriteAsync(cached.Body);
    }

    private static bool IsInterceptableMethod(string method)
        => method.Equals("POST", StringComparison.OrdinalIgnoreCase)
        || method.Equals("PUT", StringComparison.OrdinalIgnoreCase)
        || method.Equals("PATCH", StringComparison.OrdinalIgnoreCase);
}
