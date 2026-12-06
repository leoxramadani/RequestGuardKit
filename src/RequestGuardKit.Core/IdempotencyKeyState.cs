namespace RequestGuardKit.Core;

/// <summary>
/// Represents the lifecycle state of an idempotency key.
/// </summary>
public enum IdempotencyKeyState
{
    /// <summary>
    /// The key has been acquired; the request is currently being processed.
    /// </summary>
    Processing,

    /// <summary>
    /// Processing has completed and the response has been stored.
    /// </summary>
    Completed,

    /// <summary>
    /// Processing failed before a response could be stored.
    /// The key has been released and the request may be retried.
    /// </summary>
    Failed
}
