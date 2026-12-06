namespace RequestGuardKit.Core;

/// <summary>
/// Computes a deterministic fingerprint for an incoming HTTP request so that
/// a client cannot reuse an idempotency key with a different payload.
/// </summary>
public interface IRequestFingerprintProvider
{
    /// <summary>
    /// Returns a hex-encoded SHA-256 fingerprint that uniquely identifies
    /// the combination of HTTP method, path, and request body.
    /// </summary>
    Task<string> ComputeAsync(
        string httpMethod,
        string path,
        Stream requestBody,
        CancellationToken cancellationToken = default);
}
