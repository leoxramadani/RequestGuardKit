using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RequestGuardKit.AspNetCore;
using RequestGuardKit.Core;

namespace RequestGuardKit.AspNetCore.Tests;

/// <summary>
/// End-to-end middleware tests using ASP.NET Core's in-process TestServer.
/// These tests do NOT require Docker or external services.
/// </summary>
public sealed class IdempotencyMiddlewareTests : IAsyncLifetime
{
    private IHost _host = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        _host = new HostBuilder()
            .ConfigureWebHost(webBuilder =>
            {
                webBuilder.UseTestServer();
                webBuilder.ConfigureServices(services =>
                {
                    services.AddRouting();
                    services.AddIdempotency();
                });
                webBuilder.Configure(app =>
                {
                    app.UseRouting();
                    app.UseIdempotency();
                    app.UseEndpoints(endpoints =>
                    {
                        int orderCounter = 0;

                        endpoints.MapPost("/orders", async ctx =>
                        {
                            var id = Interlocked.Increment(ref orderCounter);
                            ctx.Response.StatusCode = 201;
                            ctx.Response.ContentType = "application/json";
                            await ctx.Response.WriteAsJsonAsync(new { id });
                        });

                        endpoints.MapGet("/orders", ctx =>
                        {
                            ctx.Response.StatusCode = 200;
                            return Task.CompletedTask;
                        });
                    });
                });
            })
            .Build();

        await _host.StartAsync();
        _client = _host.GetTestClient();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _host.StopAsync();
        _host.Dispose();
    }

    // -------------------------------------------------------------------------
    // Helpers
    // -------------------------------------------------------------------------

    private static StringContent JsonBody(string json)
        => new(json, System.Text.Encoding.UTF8, "application/json");

    private static HttpRequestMessage PostWithKey(
        string url, string key, string body = """{"amount":100}""")
    {
        var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonBody(body)
        };
        req.Headers.Add("Idempotency-Key", key);
        return req;
    }

    // -------------------------------------------------------------------------
    // Tests
    // -------------------------------------------------------------------------

    [Fact]
    public async Task First_request_is_processed_normally()
    {
        var resp = await _client.SendAsync(PostWithKey("/orders", Guid.NewGuid().ToString()));
        resp.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Retry_with_same_key_replays_response()
    {
        var key = Guid.NewGuid().ToString();
        var resp1 = await _client.SendAsync(PostWithKey("/orders", key));
        var resp2 = await _client.SendAsync(PostWithKey("/orders", key));

        resp1.StatusCode.Should().Be(HttpStatusCode.Created);
        resp2.StatusCode.Should().Be(HttpStatusCode.Created);
        resp2.Headers.Should().ContainKey("X-Idempotency-Replayed");
    }

    [Fact]
    public async Task Same_key_different_body_returns_422()
    {
        var key = Guid.NewGuid().ToString();
        await _client.SendAsync(PostWithKey("/orders", key, """{"amount":100}"""));
        var resp = await _client.SendAsync(PostWithKey("/orders", key, """{"amount":999}"""));

        ((int)resp.StatusCode).Should().Be(422);
    }

    [Fact]
    public async Task Request_without_key_passes_through()
    {
        var req = new HttpRequestMessage(HttpMethod.Post, "/orders")
        {
            Content = JsonBody("""{"amount":50}""")
        };
        var resp = await _client.SendAsync(req);
        resp.StatusCode.Should().Be(HttpStatusCode.Created);
        resp.Headers.Should().NotContainKey("X-Idempotency-Replayed");
    }

    [Fact]
    public async Task GET_request_ignores_idempotency_key()
    {
        var req = new HttpRequestMessage(HttpMethod.Get, "/orders");
        req.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var resp = await _client.SendAsync(req);
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
