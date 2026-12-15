namespace RequestGuardKit.Core;

/// <summary>
/// The full record stored in the idempotency store for a given key.
/// </summary>
public sealed class IdempotencyRecord
{
    /// <summary>
    /// The idempotency key provided by the client.
    /// Must be unique within the configured scope (e.g. per-tenant).
    /// </summary>
    public required string Key { get; init; }

    /// <summary>
    /// SHA-256 fingerprint of the HTTP method + path + request body.
    /// Used to detect key reuse with a different payload.
    /// </summary>
    public required string Fingerprint { get; init; }

    /// <summary>Current lifecycle state of the key.</summary>
    public IdempotencyKeyState State { get; set; } = IdempotencyKeyState.Processing;

    /// <summary>
    /// The stored response. Only populated when <see cref="State"/> is
    /// <see cref="IdempotencyKeyState.Completed"/>.
    /// </summary>
    public CachedResponse? Response { get; set; }

    /// <summary>When the record was first created (UTC).</summary>
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>When the record should be expired and eligible for deletion.</summary>
    public DateTimeOffset ExpiresAt { get; init; }

    /// <summary>
    /// Optional opaque owner token used to safely release a lock
    /// (compare-and-delete semantics). Set by the storage provider.
    /// </summary>
    public string? LockToken { get; init; }

    /// <summary>
    /// When the processing lock expires (UTC). If the owner crashes before
    /// completing, another caller may take over the key after this time.
    /// </summary>
    public DateTimeOffset? LockExpiresAt { get; set; }
}
