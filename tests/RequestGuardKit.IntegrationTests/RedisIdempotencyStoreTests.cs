using DotNet.Testcontainers.Builders;
using FluentAssertions;
using RequestGuardKit.Core;
using RequestGuardKit.Redis;
using StackExchange.Redis;
using Testcontainers.Redis;
using Xunit;

namespace RequestGuardKit.IntegrationTests;

/// <summary>
/// Integration tests for the Redis idempotency store.
/// Requires Docker Desktop to be running.
/// </summary>
[Trait("Category", "Integration")]
public sealed class RedisIdempotencyStoreTests : IAsyncLifetime
{
    private readonly RedisContainer _container = new RedisBuilder()
        .WithImage("redis:7-alpine")
        .Build();

    private RedisIdempotencyStore _store = null!;

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        var mux = await ConnectionMultiplexer.ConnectAsync(_container.GetConnectionString());
        _store = new RedisIdempotencyStore(mux);
    }

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    private static IdempotencyRecord MakeRecord(
        string key = "key-1",
        string fingerprint = "fp",
        string lockToken = "tok-1")
        => new()
        {
            Key = key,
            Fingerprint = fingerprint,
            LockToken = lockToken,
            ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(5)
        };

    [Fact]
    public async Task Acquire_new_key_returns_Acquired()
    {
        var (result, _) = await _store.TryAcquireAsync(MakeRecord());
        result.Should().Be(AcquireResult.Acquired);
    }

    [Fact]
    public async Task Second_acquire_returns_Conflict()
    {
        var r = MakeRecord(key: Guid.NewGuid().ToString());
        await _store.TryAcquireAsync(r);
        var (result, _) = await _store.TryAcquireAsync(r);
        result.Should().Be(AcquireResult.Conflict);
    }

    [Fact]
    public async Task Complete_then_acquire_returns_Completed_with_response()
    {
        var r = MakeRecord(key: Guid.NewGuid().ToString());
        await _store.TryAcquireAsync(r);
        await _store.CompleteAsync(r.Key, r.LockToken!, new CachedResponse
        {
            StatusCode = 200,
            Body = "done"u8.ToArray()
        });

        var (result, existing) = await _store.TryAcquireAsync(r);
        result.Should().Be(AcquireResult.Completed);
        existing!.Response!.StatusCode.Should().Be(200);
    }

    [Fact]
    public async Task Fingerprint_mismatch_returns_FingerprintMismatch()
    {
        var key = Guid.NewGuid().ToString();
        await _store.TryAcquireAsync(MakeRecord(key: key, fingerprint: "fp-a"));
        var (result, _) = await _store.TryAcquireAsync(MakeRecord(key: key, fingerprint: "fp-b"));
        result.Should().Be(AcquireResult.FingerprintMismatch);
    }

    [Fact]
    public async Task Release_allows_reacquire()
    {
        var r = MakeRecord(key: Guid.NewGuid().ToString());
        await _store.TryAcquireAsync(r);
        await _store.ReleaseAsync(r.Key, r.LockToken!);
        var (result, _) = await _store.TryAcquireAsync(r);
        result.Should().Be(AcquireResult.Acquired);
    }
}
