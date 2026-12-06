namespace RequestGuardKit.Core;

/// <summary>
/// A serializable snapshot of an HTTP response that can be replayed to subsequent
/// requests that carry the same idempotency key.
/// </summary>
public sealed class CachedResponse
{
    /// <summary>HTTP status code (e.g. 200, 201, 422).</summary>
    public int StatusCode { get; init; }

    /// <summary>
    /// Selected response headers to replay (e.g. Content-Type, Location).
    /// Keys are header names; values are the first header value.
    /// </summary>
    public IReadOnlyDictionary<string, string> Headers { get; init; }
        = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Raw UTF-8 body bytes of the original response.</summary>
    public byte[] Body { get; init; } = [];

    /// <summary>UTC timestamp of when the response was stored.</summary>
    public DateTimeOffset StoredAt { get; init; } = DateTimeOffset.UtcNow;
}
