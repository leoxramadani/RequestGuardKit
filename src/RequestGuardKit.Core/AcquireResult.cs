namespace RequestGuardKit.Core;

/// <summary>
/// Result returned when attempting to acquire an idempotency key.
/// </summary>
public enum AcquireResult
{
    /// <summary>The key was newly acquired; proceed with executing the operation.</summary>
    Acquired,

    /// <summary>
    /// A previous operation already completed for this key.
    /// The <see cref="IdempotencyRecord.Response"/> should be replayed.
    /// </summary>
    Completed,

    /// <summary>
    /// Another request is currently processing the same key.
    /// The caller may wait and retry, or return a 409 Conflict.
    /// </summary>
    Conflict,

    /// <summary>
    /// The key was previously used with a different request fingerprint.
    /// The caller should return a 422 Unprocessable Entity.
    /// </summary>
    FingerprintMismatch
}
