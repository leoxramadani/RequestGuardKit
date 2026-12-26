namespace RequestGuardKit.Core;

/// <summary>
/// Configuration options for the idempotency system.
/// </summary>
public sealed class IdempotencyOptions
{
    /// <summary>
    /// Name of the HTTP header that carries the idempotency key.
    /// Defaults to <c>Idempotency-Key</c>.
    /// </summary>
    public string HeaderName { get; set; } = "Idempotency-Key";

    /// <summary>
    /// How long idempotency records are retained after they are created.
    /// Defaults to 24 hours.
    /// </summary>
    public TimeSpan DefaultExpiration { get; set; } = TimeSpan.FromHours(24);

    /// <summary>
    /// What to do when two requests arrive simultaneously with the same key
    /// and the first has not yet completed.
    /// </summary>
    public ConflictBehavior OnConflict { get; set; } = ConflictBehavior.ReturnConflict;

    /// <summary>
    /// How long to wait before polling again when
    /// <see cref="ConflictBehavior.WaitAndRetry"/> is chosen.
    /// Defaults to 250 ms.
    /// </summary>
    public TimeSpan ConflictRetryDelay { get; set; } = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// Maximum number of retry attempts when
    /// <see cref="ConflictBehavior.WaitAndRetry"/> is chosen.
    /// Defaults to 8 (totalling ~2 s of waiting).
    /// </summary>
    public int ConflictMaxRetries { get; set; } = 8;

    /// <summary>
    /// HTTP status code returned to the client when a conflict cannot be
    /// resolved and <see cref="ConflictBehavior.ReturnConflict"/> is active.
    /// Defaults to 409.
    /// </summary>
    public int ConflictStatusCode { get; set; } = 409;

    /// <summary>
    /// HTTP status code returned when the same key is reused with a
    /// different request fingerprint. Defaults to 422.
    /// </summary>
    public int FingerprintMismatchStatusCode { get; set; } = 422;

    /// <summary>
    /// How long a processing lock is held before another caller can take over
    /// the key (e.g. if the original owner crashed). Defaults to 30 seconds.
    /// </summary>
    public TimeSpan LockTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// When <c>true</c>, requests to guarded endpoints without the idempotency
    /// header are rejected with HTTP 400. Defaults to <c>false</c>.
    /// </summary>
    public bool RequireKey { get; set; }

    /// <summary>
    /// Maximum allowed length for an idempotency key. Keys exceeding this length
    /// are rejected with HTTP 400. Defaults to 500.
    /// </summary>
    public int MaxKeyLength { get; set; } = 500;

    /// <summary>
    /// When <c>true</c>, idempotency keys are normalized to lowercase before
    /// scoping and storage, avoiding case-sensitivity differences between
    /// providers (e.g. SQL Server default CI collation vs Redis CS keys).
    /// Defaults to <c>false</c>.
    /// </summary>
    public bool NormalizeKeys { get; set; }

    /// <summary>
    /// When <c>true</c>, <c>IdempotencyMiddleware</c> applies to all interceptable
    /// requests (POST, PUT, PATCH) even without <c>[Idempotent]</c> or
    /// <c>.RequireIdempotency()</c>. When <c>false</c>, only endpoints with
    /// idempotency metadata are guarded. Defaults to <c>true</c>.
    /// </summary>
    public bool ApplyGlobally { get; set; } = true;

    /// <summary>
    /// Response headers allowed to be cached and replayed.
    /// Headers not in this allowlist (such as <c>Set-Cookie</c>) are never replayed.
    /// </summary>
    public HashSet<string> AllowedResponseHeaders { get; set; } = new(StringComparer.OrdinalIgnoreCase)
    {
        "Content-Type",
        "Content-Language",
        "Content-Disposition",
        "Location",
        "ETag",
        "Last-Modified",
        "Cache-Control",
        "Expires",
        "Vary"
    };

    /// <summary>
    /// Determines whether a response with the given HTTP status code should be
    /// cached. If <c>false</c>, the key is released so the client can retry.
    /// Defaults to caching all non-5xx responses (<c>statusCode &lt; 500</c>).
    /// </summary>
    public Func<int, bool> ShouldCache { get; set; } = static statusCode => statusCode < 500;

    /// <summary>
    /// Maximum response body size in bytes that will be buffered and cached.
    /// Responses larger than this limit are streamed/sent without caching and
    /// the key is released. Defaults to 10 MB.
    /// </summary>
    public long MaxResponseBodyBytes { get; set; } = 10 * 1024 * 1024;

    /// <summary>
    /// What to do when the idempotency store throws an unexpected exception
    /// (for example, Redis or SQL Server is temporarily unreachable).
    /// Defaults to <see cref="FailureBehavior.FailClosed"/>.
    /// </summary>
    public FailureBehavior OnStoreFailure { get; set; } = FailureBehavior.FailClosed;

    /// <summary>
    /// HTTP status code returned to the client when the idempotency store fails
    /// and <see cref="FailureBehavior.FailClosed"/> is active. Defaults to 503.
    /// </summary>
    public int StoreFailureStatusCode { get; set; } = 503;
}

/// <summary>Specifies how the middleware behaves when the idempotency store fails.</summary>
public enum FailureBehavior
{
    /// <summary>
    /// Reject the request with <see cref="IdempotencyOptions.StoreFailureStatusCode"/> (default 503)
    /// when the store is unavailable.
    /// </summary>
    FailClosed,

    /// <summary>
    /// Log a warning and allow the request to execute without idempotency protection
    /// when the store is unavailable.
    /// </summary>
    FailOpen
}

/// <summary>Specifies how the middleware behaves on concurrent duplicate requests.</summary>
public enum ConflictBehavior
{
    /// <summary>Immediately return <see cref="IdempotencyOptions.ConflictStatusCode"/>.</summary>
    ReturnConflict,

    /// <summary>
    /// Poll the store until the original request completes, then replay
    /// the stored response (or return a conflict if max retries are exhausted).
    /// </summary>
    WaitAndRetry
}
