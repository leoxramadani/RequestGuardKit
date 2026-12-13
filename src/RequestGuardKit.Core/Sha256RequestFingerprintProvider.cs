using System.Security.Cryptography;
using System.Text;

namespace RequestGuardKit.Core;

/// <summary>
/// Default fingerprint provider. Computes SHA-256 over
/// <c>METHOD:PATH:body-bytes</c>.
/// </summary>
public sealed class Sha256RequestFingerprintProvider : IRequestFingerprintProvider
{
    /// <summary>
    /// Computes a SHA-256 fingerprint of the request, using the HTTP method, path, and body.
    /// </summary>
    /// <param name="httpMethod"></param>
    /// <param name="path"></param>
    /// <param name="requestBody"></param>
    /// <param name="cancellationToken"></param>
    /// <returns></returns>
    public async Task<string> ComputeAsync(
        string httpMethod,
        string path,
        Stream requestBody,
        CancellationToken cancellationToken = default)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        // Prefix
        var prefix = $"{httpMethod.ToUpperInvariant()}:{path}:";
        sha.AppendData(Encoding.UTF8.GetBytes(prefix));

        // Body (stream may be non-seekable – read in chunks)
        var buffer = new byte[4096];
        int read;
        while ((read = await requestBody.ReadAsync(buffer, cancellationToken)) > 0)
            sha.AppendData(buffer, 0, read);

        var hash = sha.GetHashAndReset();
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
