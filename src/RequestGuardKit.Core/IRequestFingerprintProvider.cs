namespace RequestGuardKit.Core;

/// <summary>
/// Input context passed to <see cref="IRequestFingerprintProvider"/>.
/// </summary>
public sealed class RequestFingerprintContext
{
    /// <summary>HTTP method (e.g. POST, PUT, PATCH).</summary>
    public required string Method { get; init; }

    /// <summary>Request path (e.g. /api/orders).</summary>
    public required string Path { get; init; }

    /// <summary>Raw query string including leading <c>?</c>, or empty.</summary>
    public string QueryString { get; init; } = string.Empty;

    /// <summary>Seekable or readable request body stream.</summary>
    public required Stream Body { get; init; }
}

/// <summary>
/// Computes a deterministic fingerprint for an incoming HTTP request so that
/// a client cannot reuse an idempotency key with a different payload.
/// </summary>
public interface IRequestFingerprintProvider
{
    /// <summary>
    /// Returns a hex-encoded SHA-256 fingerprint that uniquely identifies
    /// the combination of HTTP method, path, query string, and request body.
    /// </summary>
    Task<string> ComputeAsync(
        RequestFingerprintContext context,
        CancellationToken cancellationToken = default);
}
