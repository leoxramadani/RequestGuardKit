using FluentAssertions;
using RequestGuardKit.Core;

namespace RequestGuardKit.Core.Tests;

public sealed class FingerprintProviderTests
{
    private readonly Sha256RequestFingerprintProvider _provider = new();

    [Fact]
    public async Task Same_inputs_produce_same_fingerprint()
    {
        var body = new MemoryStream("hello"u8.ToArray());
        var fp1 = await _provider.ComputeAsync(new RequestFingerprintContext
        {
            Method = "POST",
            Path = "/api/orders",
            Body = body
        });

        body.Position = 0;
        var fp2 = await _provider.ComputeAsync(new RequestFingerprintContext
        {
            Method = "POST",
            Path = "/api/orders",
            Body = body
        });

        fp1.Should().Be(fp2);
    }

    [Fact]
    public async Task Different_body_produces_different_fingerprint()
    {
        var body1 = new MemoryStream("body-a"u8.ToArray());
        var body2 = new MemoryStream("body-b"u8.ToArray());

        var fp1 = await _provider.ComputeAsync(new RequestFingerprintContext
        {
            Method = "POST",
            Path = "/api/orders",
            Body = body1
        });
        var fp2 = await _provider.ComputeAsync(new RequestFingerprintContext
        {
            Method = "POST",
            Path = "/api/orders",
            Body = body2
        });

        fp1.Should().NotBe(fp2);
    }

    [Fact]
    public async Task Different_method_produces_different_fingerprint()
    {
        var body1 = new MemoryStream("same"u8.ToArray());
        var body2 = new MemoryStream("same"u8.ToArray());

        var fp1 = await _provider.ComputeAsync(new RequestFingerprintContext
        {
            Method = "POST",
            Path = "/api/orders",
            Body = body1
        });
        var fp2 = await _provider.ComputeAsync(new RequestFingerprintContext
        {
            Method = "PUT",
            Path = "/api/orders",
            Body = body2
        });

        fp1.Should().NotBe(fp2);
    }

    [Fact]
    public async Task Different_query_string_produces_different_fingerprint()
    {
        var body1 = new MemoryStream("same"u8.ToArray());
        var body2 = new MemoryStream("same"u8.ToArray());

        var fp1 = await _provider.ComputeAsync(new RequestFingerprintContext
        {
            Method = "POST",
            Path = "/api/orders",
            QueryString = "?dryRun=true",
            Body = body1
        });
        var fp2 = await _provider.ComputeAsync(new RequestFingerprintContext
        {
            Method = "POST",
            Path = "/api/orders",
            QueryString = "?dryRun=false",
            Body = body2
        });

        fp1.Should().NotBe(fp2);
    }

    [Fact]
    public async Task Fingerprint_is_lowercase_hex_string()
    {
        var body = new MemoryStream([]);
        var fp = await _provider.ComputeAsync(new RequestFingerprintContext
        {
            Method = "POST",
            Path = "/",
            Body = body
        });

        fp.Should().MatchRegex("^[0-9a-f]{64}$");
    }
}
