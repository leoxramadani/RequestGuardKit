using FluentAssertions;
using RequestGuardKit.Core;

namespace RequestGuardKit.Core.Tests;

public sealed class InMemoryIdempotencyStoreTests
{
    private readonly InMemoryIdempotencyStore _store = new();

    private static IdempotencyRecord MakeRecord(
        string key = "key-1",
        string fingerprint = "fp-abc",
        string lockToken = "token-1")
        => new()
        {
            Key = key,
            Fingerprint = fingerprint,
            LockToken = lockToken,
            ExpiresAt = DateTimeOffset.UtcNow.AddHours(1)
        };

    [Fact]
    public async Task First_acquire_returns_Acquired()
    {
        var record = MakeRecord();
        var (result, existing) = await _store.TryAcquireAsync(record);

        result.Should().Be(AcquireResult.Acquired);
        existing.Should().BeNull();
    }

    [Fact]
    public async Task Second_acquire_same_key_returns_Conflict_while_processing()
    {
        var record = MakeRecord();
        await _store.TryAcquireAsync(record);

        var (result, _) = await _store.TryAcquireAsync(record);
        result.Should().Be(AcquireResult.Conflict);
    }

    [Fact]
    public async Task Acquire_after_complete_returns_Completed()
    {
        var record = MakeRecord();
        await _store.TryAcquireAsync(record);

        await _store.CompleteAsync(record.Key, record.LockToken!, new CachedResponse
        {
            StatusCode = 201,
            Body = "ok"u8.ToArray()
        });

        var (result, existing) = await _store.TryAcquireAsync(record);
        result.Should().Be(AcquireResult.Completed);
        existing!.Response!.StatusCode.Should().Be(201);
    }

    [Fact]
    public async Task Acquire_with_different_fingerprint_returns_FingerprintMismatch()
    {
        var record = MakeRecord(fingerprint: "fp-original");
        await _store.TryAcquireAsync(record);

        var different = MakeRecord(fingerprint: "fp-different");
        var (result, _) = await _store.TryAcquireAsync(different);

        result.Should().Be(AcquireResult.FingerprintMismatch);
    }

    [Fact]
    public async Task Release_allows_new_acquire()
    {
        var record = MakeRecord();
        await _store.TryAcquireAsync(record);
        await _store.ReleaseAsync(record.Key, record.LockToken!);

        var (result, _) = await _store.TryAcquireAsync(record);
        result.Should().Be(AcquireResult.Acquired);
    }

    [Fact]
    public async Task Concurrent_acquires_only_one_succeeds()
    {
        var record = MakeRecord();
        const int concurrency = 20;

        var tasks = Enumerable.Range(0, concurrency)
            .Select(_ => _store.TryAcquireAsync(record))
            .ToList();

        var results = await Task.WhenAll(tasks);

        results.Count(r => r.Result == AcquireResult.Acquired)
               .Should().Be(1);

        results.Count(r => r.Result == AcquireResult.Conflict)
               .Should().Be(concurrency - 1);
    }

    [Fact]
    public async Task GetAsync_returns_null_for_unknown_key()
    {
        var record = await _store.GetAsync("unknown-key");
        record.Should().BeNull();
    }

    [Fact]
    public async Task GetAsync_returns_record_after_acquire()
    {
        var record = MakeRecord();
        await _store.TryAcquireAsync(record);

        var fetched = await _store.GetAsync(record.Key);
        fetched.Should().NotBeNull();
        fetched!.State.Should().Be(IdempotencyKeyState.Processing);
    }
}
