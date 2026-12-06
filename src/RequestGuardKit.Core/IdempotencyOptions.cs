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
