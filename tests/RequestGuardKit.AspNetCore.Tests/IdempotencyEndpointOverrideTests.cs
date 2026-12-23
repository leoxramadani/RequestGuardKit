using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RequestGuardKit.Core;
using Xunit;

namespace RequestGuardKit.AspNetCore.Tests;

public sealed class IdempotencyEndpointOverrideTests
{
    [Fact]
    public async Task EndpointOverride_RequireKeyTrue_Returns400_WhenGlobalIsFalse()
    {
        var options = Options.Create(new IdempotencyOptions { RequireKey = false });
        var executor = new IdempotencyExecutor(NullLogger<IdempotencyExecutor>.Instance, options);

        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Post;
        context.Request.Path = "/api/payments";
        context.Response.Body = new MemoryStream();
        context.SetEndpoint(new Endpoint(
            _ => Task.CompletedTask,
            new EndpointMetadataCollection(new IdempotentAttribute { RequireKey = true }),
            "Payments"));

        await executor.ExecuteAsync(
            context,
            _ => Task.CompletedTask,
            new InMemoryIdempotencyStore(),
            new Sha256RequestFingerprintProvider(),
            new DefaultIdempotencyScopeProvider());

        Assert.Equal(400, context.Response.StatusCode);
    }

    [Fact]
    public async Task EndpointOverride_ExpirationSeconds_OverridesDefaultExpiration()
    {
        var options = Options.Create(new IdempotencyOptions
        {
            DefaultExpiration = TimeSpan.FromHours(24)
        });
        var executor = new IdempotencyExecutor(NullLogger<IdempotencyExecutor>.Instance, options);
        var store = new InMemoryIdempotencyStore();

        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Post;
        context.Request.Path = "/api/payments";
        context.Request.Headers["Idempotency-Key"] = "override-exp-key";
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes("{}"));
        context.Response.Body = new MemoryStream();
        context.SetEndpoint(new Endpoint(
            _ => Task.CompletedTask,
            new EndpointMetadataCollection(new IdempotentAttribute { ExpirationSeconds = 60 }),
            "Payments"));

        await executor.ExecuteAsync(
            context,
            ctx => { ctx.Response.StatusCode = 200; return Task.CompletedTask; },
            store,
            new Sha256RequestFingerprintProvider(),
            new DefaultIdempotencyScopeProvider());

        var record = await store.GetAsync("override-exp-key");
        Assert.NotNull(record);
        var ttl = record!.ExpiresAt - record.CreatedAt;
        Assert.Equal(TimeSpan.FromSeconds(60), ttl);
    }
}
