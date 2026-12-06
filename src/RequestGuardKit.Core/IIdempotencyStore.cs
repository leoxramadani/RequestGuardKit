namespace RequestGuardKit.Core;

/// <summary>
/// Abstracts the persistent storage layer for idempotency records.
/// Implementations must guarantee that <see cref="TryAcquireAsync"/> is atomic —
/// only one concurrent caller can receive <see cref="AcquireResult.Acquired"/> for a
/// given key.
/// </summary>
public interface IIdempotencyStore
{
    /// <summary>
    /// Atomically tries to acquire ownership of <paramref name="record"/>.
    /// </summary>
    /// <returns>
    /// <see cref="AcquireResult.Acquired"/>        — key created; caller may proceed.<br/>
    /// <see cref="AcquireResult.Completed"/>        — existing completed record returned via <paramref name="existing"/>.<br/>
    /// <see cref="AcquireResult.Conflict"/>         — another request holds the key.<br/>
    /// <see cref="AcquireResult.FingerprintMismatch"/> — key exists with a different fingerprint.
    /// </returns>
    Task<(AcquireResult Result, IdempotencyRecord? Existing)> TryAcquireAsync(
        IdempotencyRecord record,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Marks the key as completed and stores the serialised response.
    /// Must only be called by the owner (i.e., the caller that received
    /// <see cref="AcquireResult.Acquired"/>).
    /// </summary>
    Task CompleteAsync(
        string key,
        string lockToken,
        CachedResponse response,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Releases the key back to an unowned state so that a retry may re-attempt
    /// the operation. Called when the owning request fails before it can store a
    /// response.
    /// </summary>
    Task ReleaseAsync(
        string key,
        string lockToken,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves an existing record by key, or returns <c>null</c> if not found.
    /// </summary>
    Task<IdempotencyRecord?> GetAsync(
        string key,
        CancellationToken cancellationToken = default);
}
