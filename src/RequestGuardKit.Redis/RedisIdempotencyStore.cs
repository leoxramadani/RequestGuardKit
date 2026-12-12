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
/// <para>
/// <b>Atomicity guarantee:</b> At most one concurrent caller will receive
/// <see cref="AcquireResult.Acquired"/> for a given key, even under heavy
/// concurrency, because the initial <c>SET NX</c> is atomic in Redis.
/// </para>
/// <para>
/// <b>Crash-safety limitation:</b> If the application crashes after acquiring
/// the key but before calling <see cref="CompleteAsync"/>, the key will expire
/// after the configured TTL and the client may retry successfully.  An
/// idempotent business operation is still recommended for the underlying
/// command (e.g., using a database unique constraint on the order ID).
/// </para>
/// </summary>
public sealed class RedisIdempotencyStore : IIdempotencyStore
{
    private readonly IDatabase _db;
    private const string KeyPrefix = "rgk:idempotency:";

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

    public RedisIdempotencyStore(IConnectionMultiplexer multiplexer)
    {
        _db = multiplexer.GetDatabase();
    }

    private static string BuildKey(string key) => $"{KeyPrefix}{key}";

    /// <inheritdoc/>
    public async Task<(AcquireResult Result, IdempotencyRecord? Existing)> TryAcquireAsync(
        IdempotencyRecord record,
        CancellationToken cancellationToken = default)
    {
        var redisKey = BuildKey(record.Key);
        var ttl = record.ExpiresAt - DateTimeOffset.UtcNow;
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

        return existing.State == IdempotencyKeyState.Completed
            ? (AcquireResult.Completed, existing)
            : (AcquireResult.Conflict, existing);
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
