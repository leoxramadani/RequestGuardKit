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
public sealed class InMemoryIdempotencyStore(TimeProvider? timeProvider = null) : IIdempotencyStore
{
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;
    private readonly ConcurrentDictionary<string, IdempotencyRecord> _records = new();
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new();

    private SemaphoreSlim GetLock(string key)
        => _locks.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));

    private void TryCleanupLock(string key, SemaphoreSlim slim)
    {
        // Only remove if no other waiter is queued (CurrentCount == 0 while we hold it,
        // or we can remove before releasing if we are the only holder).
        if (!_records.ContainsKey(key))
            _locks.TryRemove(new KeyValuePair<string, SemaphoreSlim>(key, slim));
    }

    /// <inheritdoc/>
    public async Task<(AcquireResult Result, IdempotencyRecord? Existing)> TryAcquireAsync(
        IdempotencyRecord record,
        CancellationToken cancellationToken = default)
    {
        var slim = GetLock(record.Key);
        await slim.WaitAsync(cancellationToken);
        try
        {
            var now = _timeProvider.GetUtcNow();

            if (_records.TryGetValue(record.Key, out var existing))
            {
                // Expired record: remove and allow re-acquisition
                if (existing.ExpiresAt <= now)
                {
                    _records.TryRemove(record.Key, out _);
                }
                else
                {
                    // Fingerprint guard – same key, different payload
                    if (!string.Equals(existing.Fingerprint, record.Fingerprint,
                            StringComparison.OrdinalIgnoreCase))
                        return (AcquireResult.FingerprintMismatch, Clone(existing));

                    if (existing.State == IdempotencyKeyState.Completed)
                        return (AcquireResult.Completed, Clone(existing));

                    // Processing: check if lock has timed out (crash recovery)
                    if (existing.LockExpiresAt.HasValue && existing.LockExpiresAt.Value <= now)
                    {
                        _records[record.Key] = record;
                        return (AcquireResult.Acquired, null);
                    }

                    return (AcquireResult.Conflict, Clone(existing));
                }
            }

            // Key is new (or expired) – create it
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
                _records.TryRemove(key, out _);
                TryCleanupLock(key, slim);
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
        if (!_records.TryGetValue(key, out var record))
            return Task.FromResult<IdempotencyRecord?>(null);

        if (record.ExpiresAt <= _timeProvider.GetUtcNow())
        {
            _records.TryRemove(key, out _);
            return Task.FromResult<IdempotencyRecord?>(null);
        }

        return Task.FromResult<IdempotencyRecord?>(Clone(record));
    }

    /// <summary>Removes all records. Useful in test tear-down.</summary>
    public void Clear()
    {
        _records.Clear();
        _locks.Clear();
    }

    private static IdempotencyRecord Clone(IdempotencyRecord source) => new()
    {
        Key = source.Key,
        Fingerprint = source.Fingerprint,
        State = source.State,
        Response = source.Response is null
            ? null
            : new CachedResponse
            {
                StatusCode = source.Response.StatusCode,
                Headers = new Dictionary<string, string>(source.Response.Headers, StringComparer.OrdinalIgnoreCase),
                Body = source.Response.Body.ToArray()
            },
        CreatedAt = source.CreatedAt,
        ExpiresAt = source.ExpiresAt,
        LockToken = source.LockToken,
        LockExpiresAt = source.LockExpiresAt
    };
}
