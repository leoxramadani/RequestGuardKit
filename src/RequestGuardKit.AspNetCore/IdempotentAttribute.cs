using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RequestGuardKit.Core;

namespace RequestGuardKit.AspNetCore;

/// <summary>
/// Marks an MVC controller or action method as idempotent.
/// <para>
/// Use this attribute when you want opt-in idempotency on specific controller
/// endpoints without registering <see cref="IdempotencyMiddleware"/> globally
/// via <c>app.UseIdempotency()</c>.
/// </para>
/// </summary>
/// <example>
/// <code>
/// [HttpPost("orders")]
/// [Idempotent]
/// public async Task&lt;IActionResult&gt; CreateOrder([FromBody] CreateOrderRequest request)
/// {
///     ...
/// }
/// </code>
/// </example>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
public sealed class IdempotentAttribute : Attribute, IFilterFactory
{
    /// <inheritdoc/>
    public bool IsReusable => true;

    /// <summary>
    /// Creates an instance of <see cref="IdempotentResourceFilter"/> to handle the
    /// </summary>
    /// <param name="serviceProvider"></param>
    /// <returns></returns>
    public IFilterMetadata CreateInstance(IServiceProvider serviceProvider)
        => new IdempotentResourceFilter(
            serviceProvider.GetRequiredService<IIdempotencyStore>(),
            serviceProvider.GetRequiredService<IRequestFingerprintProvider>(),
            serviceProvider.GetRequiredService<IOptions<IdempotencyOptions>>(),
            serviceProvider.GetRequiredService<ILogger<IdempotentResourceFilter>>());
}

/// <summary>
/// Resource filter backing <see cref="IdempotentAttribute"/>.
/// Runs before MVC model binding so the raw request body can be buffered and
/// fingerprinted, and buffers the action response for replay.
/// </summary>
internal sealed class IdempotentResourceFilter : IAsyncResourceFilter
{
    private readonly IIdempotencyStore _store;
    private readonly IRequestFingerprintProvider _fingerprintProvider;
    private readonly IdempotencyOptions _options;
    private readonly ILogger<IdempotentResourceFilter> _logger;

    public IdempotentResourceFilter(
        IIdempotencyStore store,
        IRequestFingerprintProvider fingerprintProvider,
        IOptions<IdempotencyOptions> options,
        ILogger<IdempotentResourceFilter> logger)
    {
        _store = store;
        _fingerprintProvider = fingerprintProvider;
        _options = options.Value;
        _logger = logger;
    }

    public async Task OnResourceExecutionAsync(
        ResourceExecutingContext context,
        ResourceExecutionDelegate next)
    {
        var httpContext = context.HttpContext;

        if (!IsInterceptableMethod(httpContext.Request.Method))
        {
            await next();
            return;
        }

        if (!httpContext.Request.Headers.TryGetValue(_options.HeaderName, out var keyValues)
            || string.IsNullOrWhiteSpace(keyValues))
        {
            await next();
            return;
        }

        var key = keyValues.ToString().Trim();
        _logger.LogDebug("Idempotency key received on [Idempotent] endpoint: {Key}", key);

        httpContext.Request.EnableBuffering();

        var fingerprint = await _fingerprintProvider.ComputeAsync(
            httpContext.Request.Method,
            httpContext.Request.Path,
            httpContext.Request.Body,
            httpContext.RequestAborted);

        httpContext.Request.Body.Position = 0;

        var lockToken = Guid.NewGuid().ToString("N");
        var record = new IdempotencyRecord
        {
            Key = key,
            Fingerprint = fingerprint,
            LockToken = lockToken,
            ExpiresAt = DateTimeOffset.UtcNow.Add(_options.DefaultExpiration)
        };

        var (result, existing) = await _store.TryAcquireAsync(record, httpContext.RequestAborted);

        switch (result)
        {
            case AcquireResult.Acquired:
                await HandleAcquiredAsync(httpContext, next, key, lockToken);
                break;

            case AcquireResult.Completed:
                await ReplayResponseAsync(httpContext, existing!.Response!);
                break;

            case AcquireResult.FingerprintMismatch:
                _logger.LogWarning(
                    "Idempotency key {Key} reused with a different payload (fingerprint mismatch).", key);
                httpContext.Response.StatusCode = _options.FingerprintMismatchStatusCode;
                await httpContext.Response.WriteAsJsonAsync(new
                {
                    error = "idempotency_key_reused",
                    message = "The idempotency key was already used with a different request payload."
                });
                break;

            case AcquireResult.Conflict:
                await HandleConflictAsync(httpContext, key);
                break;
        }
    }

    private async Task HandleAcquiredAsync(
        HttpContext httpContext,
        ResourceExecutionDelegate next,
        string key,
        string lockToken)
    {
        var originalBody = httpContext.Response.Body;
        using var buffer = new MemoryStream();
        httpContext.Response.Body = buffer;

        ResourceExecutedContext executedContext;
        try
        {
            executedContext = await next();
        }
        catch
        {
            httpContext.Response.Body = originalBody;
            await _store.ReleaseAsync(key, lockToken, CancellationToken.None);
            throw;
        }

        if (executedContext.Exception is not null && !executedContext.ExceptionHandled)
        {
            httpContext.Response.Body = originalBody;
            await _store.ReleaseAsync(key, lockToken, CancellationToken.None);
            return;
        }

        httpContext.Response.Body = originalBody;

        buffer.Position = 0;
        var bodyBytes = buffer.ToArray();

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (headerKey, values) in httpContext.Response.Headers)
        {
            if (!string.IsNullOrEmpty(values))
                headers[headerKey] = values.ToString();
        }

        var cached = new CachedResponse
        {
            StatusCode = httpContext.Response.StatusCode,
            Headers = headers,
            Body = bodyBytes
        };

        await _store.CompleteAsync(key, lockToken, cached, CancellationToken.None);
        await originalBody.WriteAsync(bodyBytes);

        _logger.LogDebug("Idempotency key {Key} completed on [Idempotent] endpoint.", key);
    }

    private async Task HandleConflictAsync(HttpContext httpContext, string key)
    {
        if (_options.OnConflict == ConflictBehavior.WaitAndRetry)
        {
            for (var attempt = 0; attempt < _options.ConflictMaxRetries; attempt++)
            {
                await Task.Delay(_options.ConflictRetryDelay, httpContext.RequestAborted);

                var record = await _store.GetAsync(key, httpContext.RequestAborted);
                if (record?.State == IdempotencyKeyState.Completed)
                {
                    await ReplayResponseAsync(httpContext, record.Response!);
                    return;
                }
            }
        }

        _logger.LogWarning("Idempotency conflict for key {Key}; returning {Code}.",
            key, _options.ConflictStatusCode);

        httpContext.Response.StatusCode = _options.ConflictStatusCode;
        await httpContext.Response.WriteAsJsonAsync(new
        {
            error = "idempotency_conflict",
            message = "A request with this idempotency key is currently being processed."
        });
    }

    private static async Task ReplayResponseAsync(HttpContext httpContext, CachedResponse cached)
    {
        httpContext.Response.StatusCode = cached.StatusCode;

        foreach (var (headerKey, value) in cached.Headers)
        {
            if (string.Equals(headerKey, "Transfer-Encoding", StringComparison.OrdinalIgnoreCase)
                || string.Equals(headerKey, "Content-Length", StringComparison.OrdinalIgnoreCase))
                continue;

            httpContext.Response.Headers[headerKey] = value;
        }

        httpContext.Response.Headers["X-Idempotency-Replayed"] = "true";
        await httpContext.Response.Body.WriteAsync(cached.Body);
    }

    private static bool IsInterceptableMethod(string method)
        => method.Equals("POST", StringComparison.OrdinalIgnoreCase)
        || method.Equals("PUT", StringComparison.OrdinalIgnoreCase)
        || method.Equals("PATCH", StringComparison.OrdinalIgnoreCase);
}
