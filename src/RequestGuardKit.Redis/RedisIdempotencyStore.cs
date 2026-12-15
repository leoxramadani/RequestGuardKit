using System.Text.Json;
using RequestGuardKit.Core;
using StackExchange.Redis;

namespace RequestGuardKit.Redis;

/// <summary>
/// Redis-backed idempotency store.
/// <para>
/// Uses <c>SET key value NX EX ttl</c> for atomic key acquisition and Lua scripts
/// for guarded state transitions (compare-and-swap semantics).
/// </para>
/// </summary>
public sealed class RedisIdempotencyStore(
    IConnectionMultiplexer multiplexer,
    string keyPrefix = "rgk:idempotency:",
    TimeProvider? timeProvider = null) : IIdempotencyStore
{
    private readonly IDatabase _db = multiplexer.GetDatabase();
    private readonly string _keyPrefix = keyPrefix;
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    // Lua: compare-and-delete — only delete if lock token matches
    private const string ReleaseScript = """
    local existing = redis.call("GET", KEYS[1])
    if not existing then return 0 end
    local record = cjson.decode(existing)
    if record.lockToken == ARGV[1] then
        return redis.call("DEL", KEYS[1])
    end
    return 0
    """;

    // Lua: compare-and-update — only update state if lock token matches
    private const string CompleteScript = """
    local existing = redis.call("GET", KEYS[1])
    if not existing then return 0 end
    local record = cjson.decode(existing)
    if record.lockToken == ARGV[1] then
        redis.call("SET", KEYS[1], ARGV[2], "KEEPTTL")
        return 1
    end
    return 0
    """;

    // Lua: compare-and-takeover — only overwrite if lock token still matches the timed-out owner
    private const string TakeoverScript = """
    local existing = redis.call("GET", KEYS[1])
    if not existing then return 0 end
    local record = cjson.decode(existing)
    if record.lockToken == ARGV[1] then
        redis.call("SET", KEYS[1], ARGV[2], "PX", ARGV[3])
        return 1
    end
    return 0
    """;

    private string BuildKey(string key) => $"{_keyPrefix}{key}";

    /// <inheritdoc/>
    public async Task<(AcquireResult Result, IdempotencyRecord? Existing)> TryAcquireAsync(
        IdempotencyRecord record,
        CancellationToken cancellationToken = default)
    {
        var redisKey = BuildKey(record.Key);
        var now = _timeProvider.GetUtcNow();
        var ttl = record.ExpiresAt - now;
        if (ttl <= TimeSpan.Zero) ttl = TimeSpan.FromHours(24);

        var json = JsonSerializer.Serialize(record, RedisSerializerContext.Default.IdempotencyRecord);

        // Atomic SET NX — only sets the value if the key doesn't exist
        var acquired = await _db.StringSetAsync(redisKey, json, ttl, When.NotExists);

        if (acquired)
            return (AcquireResult.Acquired, null);

        // Key already exists — read the existing record
        var existingJson = await _db.StringGetAsync(redisKey);
        if (!existingJson.HasValue)
        {
            // Race: expired between SET NX and GET — try once more
            acquired = await _db.StringSetAsync(redisKey, json, ttl, When.NotExists);
            return acquired
                ? (AcquireResult.Acquired, null)
                : (AcquireResult.Conflict, null);
        }

        var existing = JsonSerializer.Deserialize(
            existingJson.ToString(),
            RedisSerializerContext.Default.IdempotencyRecord);

        if (existing is null)
            return (AcquireResult.Conflict, null);

        if (!string.Equals(existing.Fingerprint, record.Fingerprint,
                StringComparison.OrdinalIgnoreCase))
            return (AcquireResult.FingerprintMismatch, existing);

        if (existing.State == IdempotencyKeyState.Completed)
            return (AcquireResult.Completed, existing);

        // Processing: check if lock has timed out (crash recovery)
        if (existing.LockExpiresAt.HasValue && existing.LockExpiresAt.Value <= now)
        {
            var ttlMs = (long)Math.Max(1, ttl.TotalMilliseconds);
            var tookOver = (int)await _db.ScriptEvaluateAsync(
                TakeoverScript,
                [redisKey],
                [existing.LockToken ?? string.Empty, json, ttlMs]);

            if (tookOver == 1)
                return (AcquireResult.Acquired, null);
        }

        return (AcquireResult.Conflict, existing);
    }

    /// <inheritdoc/>
    public async Task CompleteAsync(
        string key,
        string lockToken,
        CachedResponse response,
        CancellationToken cancellationToken = default)
    {
        var existing = await GetAsync(key, cancellationToken);
        if (existing is null) return;

        existing.State = IdempotencyKeyState.Completed;
        existing.Response = response;

        var json = JsonSerializer.Serialize(
            existing, RedisSerializerContext.Default.IdempotencyRecord);

        // The script re-checks the lock token atomically before overwriting
        await _db.ScriptEvaluateAsync(
            CompleteScript,
            [BuildKey(key)],
            [lockToken, json]);
    }

    /// <inheritdoc/>
    public async Task ReleaseAsync(
        string key,
        string lockToken,
        CancellationToken cancellationToken = default)
    {
        var redisKey = BuildKey(key);
        await _db.ScriptEvaluateAsync(
            ReleaseScript,
            [redisKey],
            [lockToken]);
    }

    /// <inheritdoc/>
    public async Task<IdempotencyRecord?> GetAsync(
        string key,
        CancellationToken cancellationToken = default)
    {
        var json = await _db.StringGetAsync(BuildKey(key));
        if (!json.HasValue) return null;

        return JsonSerializer.Deserialize(
            json.ToString(),
            RedisSerializerContext.Default.IdempotencyRecord);
    }
}
