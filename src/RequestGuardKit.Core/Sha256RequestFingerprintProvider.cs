using System.Security.Cryptography;
using System.Text;

namespace RequestGuardKit.Core;

/// <summary>
/// Default fingerprint provider. Computes SHA-256 over
/// <c>METHOD:PATHQUERY:body-bytes</c>.
/// </summary>
public sealed class Sha256RequestFingerprintProvider : IRequestFingerprintProvider
{
    /// <inheritdoc/>
    public async Task<string> ComputeAsync(
        RequestFingerprintContext context,
        CancellationToken cancellationToken = default)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        // Prefix: METHOD:PATHQUERY:
        var prefix = $"{context.Method.ToUpperInvariant()}:{context.Path}{context.QueryString}:";
        sha.AppendData(Encoding.UTF8.GetBytes(prefix));

        // Body (stream may be non-seekable – read in chunks)
        var buffer = new byte[4096];
        int read;
        while ((read = await context.Body.ReadAsync(buffer, cancellationToken)) > 0)
            sha.AppendData(buffer, 0, read);

        var hash = sha.GetHashAndReset();
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
