using System.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RequestGuardKit.Core;

namespace RequestGuardKit.AspNetCore;

/// <summary>
/// Shared idempotency execution engine used by <see cref="IdempotencyMiddleware"/>.
/// </summary>
public sealed class IdempotencyExecutor(
    ILogger<IdempotencyExecutor> logger,
    IOptions<IdempotencyOptions> options,
    TimeProvider? timeProvider = null)
{
    private readonly ILogger<IdempotencyExecutor> _logger = logger;
    private readonly IdempotencyOptions _options = options.Value;
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    /// <summary>
    /// Executes idempotency handling for <paramref name="context"/>.
    /// </summary>
    public async Task ExecuteAsync(
        HttpContext context,
        RequestDelegate next,
        IIdempotencyStore store,
        IRequestFingerprintProvider fingerprintProvider,
        IIdempotencyScopeProvider scopeProvider)
    {
        if (!IsInterceptableMethod(context.Request.Method))
        {
            await next(context);
            return;
        }

        var endpointMetadata = context.GetEndpoint()?.Metadata.GetMetadata<IdempotentAttribute>();
        var requireKey = endpointMetadata is { HasRequireKeyOverride: true }
            ? endpointMetadata.RequireKey
            : _options.RequireKey;
        var expiration = endpointMetadata is { ExpirationSeconds: > 0 }
            ? TimeSpan.FromSeconds(endpointMetadata.ExpirationSeconds)
            : _options.DefaultExpiration;
        var onStoreFailure = endpointMetadata is { HasOnStoreFailureOverride: true }
            ? endpointMetadata.OnStoreFailure
            : _options.OnStoreFailure;

        if (!context.Request.Headers.TryGetValue(_options.HeaderName, out var keyValues)
            || string.IsNullOrWhiteSpace(keyValues))
        {
            if (requireKey)
            {
                await WriteProblemAsync(
                    context,
                    StatusCodes.Status400BadRequest,
                    "Missing idempotency key",
                    $"The '{_options.HeaderName}' header is required.");
                return;
            }

            await next(context);
            return;
        }

        var rawKey = keyValues.ToString().Trim();
        if (rawKey.Length > _options.MaxKeyLength)
        {
            await WriteProblemAsync(
                context,
                StatusCodes.Status400BadRequest,
                "Invalid idempotency key",
                $"The '{_options.HeaderName}' header must not exceed {_options.MaxKeyLength} characters.");
            return;
        }

        var normalizedKey = _options.NormalizeKeys ? rawKey.ToLowerInvariant() : rawKey;
        var scope = await scopeProvider.GetScopeAsync(context, context.RequestAborted);
        var scopedKey = string.IsNullOrEmpty(scope) ? normalizedKey : $"{scope}:{normalizedKey}";

        _logger.LogDebug("Idempotency key received: {Key}", scopedKey);

        context.Request.EnableBuffering();

        var fingerprintContext = new RequestFingerprintContext
        {
            Method = context.Request.Method,
            Path = context.Request.Path.Value ?? string.Empty,
            QueryString = context.Request.QueryString.Value ?? string.Empty,
            Body = context.Request.Body
        };

        var fingerprint = await fingerprintProvider.ComputeAsync(fingerprintContext, context.RequestAborted);
        context.Request.Body.Position = 0;

        var lockToken = Guid.NewGuid().ToString("N");
        var now = _timeProvider.GetUtcNow();
        var record = new IdempotencyRecord
        {
            Key = scopedKey,
            Fingerprint = fingerprint,
            LockToken = lockToken,
            CreatedAt = now,
            ExpiresAt = now.Add(expiration),
            LockExpiresAt = now.Add(_options.LockTimeout)
        };

        using var activity = IdempotencyDiagnostics.ActivitySource.StartActivity("Idempotency.Execute");
        activity?.SetTag("idempotency.key", scopedKey);

        AcquireResult result;
        IdempotencyRecord? existing;
        try
        {
            (result, existing) = await store.TryAcquireAsync(record, context.RequestAborted);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            IdempotencyDiagnostics.StoreErrors.Add(1);
            activity?.SetTag("idempotency.outcome", "store_error");
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);

            if (onStoreFailure == FailureBehavior.FailOpen)
            {
                _logger.LogWarning(
                    ex,
                    "Idempotency store failed for key {Key}; failing open and executing request without idempotency.",
                    scopedKey);
                await next(context);
                return;
            }

            _logger.LogError(
                ex,
                "Idempotency store failed for key {Key}; failing closed with status {StatusCode}.",
                scopedKey,
                _options.StoreFailureStatusCode);
            await WriteProblemAsync(
                context,
                _options.StoreFailureStatusCode,
                "Idempotency store unavailable",
                "The idempotency store is currently unavailable.");
            return;
        }

        switch (result)
        {
            case AcquireResult.Acquired:
                IdempotencyDiagnostics.Misses.Add(1);
                activity?.SetTag("idempotency.outcome", "acquired");
                await HandleAcquiredAsync(context, next, store, scopedKey, lockToken);
                break;

            case AcquireResult.Completed:
                IdempotencyDiagnostics.Hits.Add(1);
                activity?.SetTag("idempotency.outcome", "replayed");
                await ReplayResponseAsync(context, existing!.Response!);
                break;

            case AcquireResult.FingerprintMismatch:
                IdempotencyDiagnostics.FingerprintMismatches.Add(1);
                activity?.SetTag("idempotency.outcome", "fingerprint_mismatch");
                _logger.LogWarning(
                    "Idempotency key {Key} reused with a different payload (fingerprint mismatch).", scopedKey);
                await WriteProblemAsync(
                    context,
                    _options.FingerprintMismatchStatusCode,
                    "Idempotency key reused",
                    "The idempotency key was already used with a different request payload.");
                break;

            case AcquireResult.Conflict:
                IdempotencyDiagnostics.Conflicts.Add(1);
                activity?.SetTag("idempotency.outcome", "conflict");
                await HandleConflictAsync(context, next, store, scopedKey, record);
                break;
        }
    }

    private async Task HandleAcquiredAsync(
        HttpContext context,
        RequestDelegate next,
        IIdempotencyStore store,
        string scopedKey,
        string lockToken)
    {
        var originalBody = context.Response.Body;
        using var buffer = new MemoryStream();
        context.Response.Body = buffer;

        try
        {
            await next(context);
        }
        catch
        {
            await store.ReleaseAsync(scopedKey, lockToken, CancellationToken.None);
            throw;
        }
        finally
        {
            context.Response.Body = originalBody;
        }

        if (!_options.ShouldCache(context.Response.StatusCode))
        {
            await store.ReleaseAsync(scopedKey, lockToken, CancellationToken.None);
            buffer.Position = 0;
            await buffer.CopyToAsync(originalBody);
            return;
        }

        if (buffer.Length > _options.MaxResponseBodyBytes)
        {
            _logger.LogWarning(
                "Response body for key {Key} ({Bytes} bytes) exceeds MaxResponseBodyBytes ({Max} bytes); skipping cache.",
                scopedKey, buffer.Length, _options.MaxResponseBodyBytes);
            await store.ReleaseAsync(scopedKey, lockToken, CancellationToken.None);
            buffer.Position = 0;
            await buffer.CopyToAsync(originalBody);
            return;
        }

        buffer.Position = 0;
        var bodyBytes = buffer.ToArray();

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (headerKey, values) in context.Response.Headers)
        {
            if (!string.IsNullOrEmpty(values) && _options.AllowedResponseHeaders.Contains(headerKey))
                headers[headerKey] = values.ToString();
        }

        var cached = new CachedResponse
        {
            StatusCode = context.Response.StatusCode,
            Headers = headers,
            Body = bodyBytes
        };

        try
        {
            await store.CompleteAsync(scopedKey, lockToken, cached, CancellationToken.None);
            _logger.LogDebug("Idempotency key {Key} completed and response cached.", scopedKey);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to persist completed idempotency record for key {Key}; sending response anyway.", scopedKey);
        }

        await originalBody.WriteAsync(bodyBytes);
    }

    private async Task HandleConflictAsync(
        HttpContext context,
        RequestDelegate next,
        IIdempotencyStore store,
        string scopedKey,
        IdempotencyRecord attemptRecord)
    {
        if (_options.OnConflict == ConflictBehavior.WaitAndRetry)
        {
            for (var attempt = 0; attempt < _options.ConflictMaxRetries; attempt++)
            {
                await Task.Delay(_options.ConflictRetryDelay, _timeProvider, context.RequestAborted);

                var record = await store.GetAsync(scopedKey, context.RequestAborted);
                if (record is null)
                {
                    // Owner released the key; try to acquire it
                    var (retryResult, retryExisting) = await store.TryAcquireAsync(attemptRecord, context.RequestAborted);
                    if (retryResult == AcquireResult.Acquired)
                    {
                        await HandleAcquiredAsync(context, next, store, scopedKey, attemptRecord.LockToken!);
                        return;
                    }
                    if (retryResult == AcquireResult.Completed && retryExisting?.Response is not null)
                    {
                        await ReplayResponseAsync(context, retryExisting.Response);
                        return;
                    }
                }
                else if (record.State == IdempotencyKeyState.Completed && record.Response is not null)
                {
                    await ReplayResponseAsync(context, record.Response);
                    return;
                }
            }
        }

        _logger.LogWarning("Idempotency conflict for key {Key}; returning {Code}.",
            scopedKey, _options.ConflictStatusCode);

        var retryAfterSeconds = Math.Max(1, (int)Math.Ceiling(_options.ConflictRetryDelay.TotalSeconds));
        context.Response.Headers.RetryAfter = retryAfterSeconds.ToString();

        await WriteProblemAsync(
            context,
            _options.ConflictStatusCode,
            "Idempotency conflict",
            "A request with this idempotency key is currently being processed.");
    }

    private async Task ReplayResponseAsync(HttpContext context, CachedResponse cached)
    {
        context.Response.StatusCode = cached.StatusCode;

        foreach (var (headerKey, value) in cached.Headers)
        {
            if (string.Equals(headerKey, "Transfer-Encoding", StringComparison.OrdinalIgnoreCase)
                || string.Equals(headerKey, "Content-Length", StringComparison.OrdinalIgnoreCase)
                || !_options.AllowedResponseHeaders.Contains(headerKey))
                continue;

            context.Response.Headers[headerKey] = value;
        }

        context.Response.Headers["X-Idempotency-Replayed"] = "true";
        await context.Response.Body.WriteAsync(cached.Body);
    }

    private static Task WriteProblemAsync(
        HttpContext context,
        int statusCode,
        string title,
        string detail)
    {
        context.Response.StatusCode = statusCode;
        return context.Response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = detail
        });
    }

    private static bool IsInterceptableMethod(string method)
        => method.Equals("POST", StringComparison.OrdinalIgnoreCase)
        || method.Equals("PUT", StringComparison.OrdinalIgnoreCase)
        || method.Equals("PATCH", StringComparison.OrdinalIgnoreCase);
}
