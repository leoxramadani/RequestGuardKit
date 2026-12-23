using System.Diagnostics.Metrics;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RequestGuardKit.Core;
using Xunit;

namespace RequestGuardKit.AspNetCore.Tests;

public sealed class IdempotencyResilienceAndObservabilityTests
{
    private sealed class ThrowingStore : IIdempotencyStore
    {
        public Task<(AcquireResult Result, IdempotencyRecord? Existing)> TryAcquireAsync(
            IdempotencyRecord record, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Simulated store outage");

        public Task CompleteAsync(string key, string lockToken, CachedResponse response, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task ReleaseAsync(string key, string lockToken, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task<IdempotencyRecord?> GetAsync(string key, CancellationToken cancellationToken = default)
            => Task.FromResult<IdempotencyRecord?>(null);
    }

    private static DefaultHttpContext CreatePostContext(string key = "test-key")
    {
        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Post;
        context.Request.Path = "/api/orders";
        context.Request.Headers["Idempotency-Key"] = key;
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes("{\"item\":1}"));
        context.Response.Body = new MemoryStream();
        return context;
    }

    [Fact]
    public async Task StoreFailure_FailClosed_Returns503()
    {
        var options = Options.Create(new IdempotencyOptions
        {
            OnStoreFailure = FailureBehavior.FailClosed,
            StoreFailureStatusCode = 503
        });
        var executor = new IdempotencyExecutor(NullLogger<IdempotencyExecutor>.Instance, options);
        var context = CreatePostContext();
        var nextCalled = false;

        await executor.ExecuteAsync(
            context,
            _ => { nextCalled = true; return Task.CompletedTask; },
            new ThrowingStore(),
            new Sha256RequestFingerprintProvider(),
            new DefaultIdempotencyScopeProvider());

        Assert.False(nextCalled);
        Assert.Equal(503, context.Response.StatusCode);
    }

    [Fact]
    public async Task StoreFailure_FailOpen_ExecutesNextRequest()
    {
        var options = Options.Create(new IdempotencyOptions
        {
            OnStoreFailure = FailureBehavior.FailOpen
        });
        var executor = new IdempotencyExecutor(NullLogger<IdempotencyExecutor>.Instance, options);
        var context = CreatePostContext();
        var nextCalled = false;

        await executor.ExecuteAsync(
            context,
            ctx =>
            {
                nextCalled = true;
                ctx.Response.StatusCode = 201;
                return Task.CompletedTask;
            },
            new ThrowingStore(),
            new Sha256RequestFingerprintProvider(),
            new DefaultIdempotencyScopeProvider());

        Assert.True(nextCalled);
        Assert.Equal(201, context.Response.StatusCode);
    }

    [Fact]
    public async Task Diagnostics_RecordsMissAndHitCounters()
    {
        long misses = 0;
        long hits = 0;
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, meterListener) =>
        {
            if (instrument.Meter.Name == IdempotencyDiagnostics.MeterName)
                meterListener.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<long>((instrument, measurement, _, _) =>
        {
            if (instrument.Name == "idempotency.misses")
                Interlocked.Add(ref misses, measurement);
            else if (instrument.Name == "idempotency.hits")
                Interlocked.Add(ref hits, measurement);
        });
        listener.Start();

        var options = Options.Create(new IdempotencyOptions());
        var executor = new IdempotencyExecutor(NullLogger<IdempotencyExecutor>.Instance, options);
        var store = new InMemoryIdempotencyStore();
        var fingerprint = new Sha256RequestFingerprintProvider();
        var scope = new DefaultIdempotencyScopeProvider();

        var ctx1 = CreatePostContext("metrics-key-1");
        await executor.ExecuteAsync(ctx1, ctx => { ctx.Response.StatusCode = 200; return Task.CompletedTask; }, store, fingerprint, scope);

        var ctx2 = CreatePostContext("metrics-key-1");
        await executor.ExecuteAsync(ctx2, _ => Task.CompletedTask, store, fingerprint, scope);

        Assert.True(misses >= 1);
        Assert.True(hits >= 1);
    }
}
