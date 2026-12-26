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
    Completed
}
