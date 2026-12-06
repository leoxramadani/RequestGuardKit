using System.Collections.Concurrent;

namespace RequestGuardKit.Core;

/// <summary>
/// Thread-safe, in-process idempotency store backed by a
/// <see cref="ConcurrentDictionary{TKey,TValue}"/>.
/// <para>
/// <b>Intended for unit testing and single-instance development only.</b>
/// It does not survive process restarts and cannot coordinate across multiple
/// application instances.
/// </para>
/// </summary>
public sealed class InMemoryIdempotencyStore : IIdempotencyStore
{
    // The lock object is SemaphoreSlim per key to avoid holding a global lock
    // during the await.  We keep a separate dictionary for the slim locks.
    private readonly ConcurrentDictionary<string, IdempotencyRecord> _records = new();
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new();

    private SemaphoreSlim GetLock(string key)
        => _locks.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));

    /// <inheritdoc/>
    public async Task<(AcquireResult Result, IdempotencyRecord? Existing)> TryAcquireAsync(
        IdempotencyRecord record,
        CancellationToken cancellationToken = default)
    {
        var slim = GetLock(record.Key);
        await slim.WaitAsync(cancellationToken);
        try
        {
            if (_records.TryGetValue(record.Key, out var existing))
            {
                // Fingerprint guard – same key, different payload
                if (!string.Equals(existing.Fingerprint, record.Fingerprint,
                        StringComparison.OrdinalIgnoreCase))
                    return (AcquireResult.FingerprintMismatch, existing);

                return existing.State == IdempotencyKeyState.Completed
                    ? (AcquireResult.Completed, existing)
                    : (AcquireResult.Conflict, existing);
            }

            // Key is new – create it
            _records[record.Key] = record;
            return (AcquireResult.Acquired, null);
        }
        finally
        {
            slim.Release();
        }
    }

    /// <inheritdoc/>
    public async Task CompleteAsync(
        string key,
        string lockToken,
        CachedResponse response,
        CancellationToken cancellationToken = default)
    {
        var slim = GetLock(key);
        await slim.WaitAsync(cancellationToken);
        try
        {
            if (_records.TryGetValue(key, out var record) &&
                record.LockToken == lockToken)
            {
                record.State = IdempotencyKeyState.Completed;
                record.Response = response;
            }
        }
        finally
        {
            slim.Release();
        }
    }

    /// <inheritdoc/>
    public async Task ReleaseAsync(
        string key,
        string lockToken,
        CancellationToken cancellationToken = default)
    {
        var slim = GetLock(key);
        await slim.WaitAsync(cancellationToken);
        try
        {
            if (_records.TryGetValue(key, out var record) &&
                record.LockToken == lockToken)
            {
                // Remove the record so the client can retry with the same key
                _records.TryRemove(key, out _);
            }
        }
        finally
        {
            slim.Release();
        }
    }

    /// <inheritdoc/>
    public Task<IdempotencyRecord?> GetAsync(
        string key,
        CancellationToken cancellationToken = default)
    {
        _records.TryGetValue(key, out var record);
        return Task.FromResult(record);
    }

    /// <summary>Removes all records. Useful in test tear-down.</summary>
    public void Clear()
    {
        _records.Clear();
        _locks.Clear();
    }
}
