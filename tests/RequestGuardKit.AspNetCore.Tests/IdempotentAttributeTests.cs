using System.Net;
using System.Net.Http.Json;
using System.Text;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RequestGuardKit.AspNetCore;

namespace RequestGuardKit.AspNetCore.Tests;

/// <summary>
/// Tests for opt-in <see cref="IdempotentAttribute"/> on MVC controller actions
/// without global <c>app.UseIdempotency()</c> middleware.
/// </summary>
public sealed class IdempotentAttributeTests : IAsyncLifetime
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
                    services.AddControllers()
                        .AddApplicationPart(typeof(TestOrdersController).Assembly);
                    services.AddIdempotency();
                });
                webBuilder.Configure(app =>
                {
                    app.UseRouting();
                    // Deliberately NOT calling app.UseIdempotency() — opt-in via [Idempotent] only
                    app.UseEndpoints(endpoints => endpoints.MapControllers());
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

    private static HttpRequestMessage PostWithKey(string url, string? key, string body = """{"amount":100}""")
    {
        var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        if (key is not null)
            req.Headers.Add("Idempotency-Key", key);
        return req;
    }

    [Fact]
    public async Task Idempotent_action_replays_response_on_retry()
    {
        var key = Guid.NewGuid().ToString();

        var resp1 = await _client.SendAsync(PostWithKey("/api/attr-orders/guarded", key));
        var resp2 = await _client.SendAsync(PostWithKey("/api/attr-orders/guarded", key));

        resp1.StatusCode.Should().Be(HttpStatusCode.Created);
        resp2.StatusCode.Should().Be(HttpStatusCode.Created);
        resp2.Headers.Should().ContainKey("X-Idempotency-Replayed");

        var body1 = await resp1.Content.ReadFromJsonAsync<OrderResult>();
        var body2 = await resp2.Content.ReadFromJsonAsync<OrderResult>();
        body2!.Id.Should().Be(body1!.Id);
    }

    [Fact]
    public async Task Non_decorated_action_is_not_guarded()
    {
        var key = Guid.NewGuid().ToString();

        var resp1 = await _client.SendAsync(PostWithKey("/api/attr-orders/unguarded", key));
        var resp2 = await _client.SendAsync(PostWithKey("/api/attr-orders/unguarded", key));

        resp1.StatusCode.Should().Be(HttpStatusCode.Created);
        resp2.StatusCode.Should().Be(HttpStatusCode.Created);
        resp2.Headers.Should().NotContainKey("X-Idempotency-Replayed");

        var body1 = await resp1.Content.ReadFromJsonAsync<OrderResult>();
        var body2 = await resp2.Content.ReadFromJsonAsync<OrderResult>();
        body2!.Id.Should().NotBe(body1!.Id);
    }

    [Fact]
    public async Task Idempotent_action_returns_422_on_different_payload()
    {
        var key = Guid.NewGuid().ToString();

        await _client.SendAsync(PostWithKey("/api/attr-orders/guarded", key, """{"amount":100}"""));
        var resp = await _client.SendAsync(PostWithKey("/api/attr-orders/guarded", key, """{"amount":999}"""));

        ((int)resp.StatusCode).Should().Be(422);
    }

    [Fact]
    public async Task Idempotent_action_passes_through_without_key()
    {
        var resp = await _client.SendAsync(PostWithKey("/api/attr-orders/guarded", null));

        resp.StatusCode.Should().Be(HttpStatusCode.Created);
        resp.Headers.Should().NotContainKey("X-Idempotency-Replayed");
    }

    public sealed record OrderResult(int Id, int Amount);
    public sealed record CreateOrderDto(int Amount);
}

[ApiController]
[Route("api/attr-orders")]
public sealed class TestOrdersController : ControllerBase
{
    private static int _counter;

    [HttpPost("guarded")]
    [Idempotent]
    public IActionResult CreateGuarded([FromBody] IdempotentAttributeTests.CreateOrderDto dto)
    {
        var id = Interlocked.Increment(ref _counter);
        return Created($"/api/attr-orders/{id}", new IdempotentAttributeTests.OrderResult(id, dto.Amount));
    }

    [HttpPost("unguarded")]
    public IActionResult CreateUnguarded([FromBody] IdempotentAttributeTests.CreateOrderDto dto)
    {
        var id = Interlocked.Increment(ref _counter);
        return Created($"/api/attr-orders/{id}", new IdempotentAttributeTests.OrderResult(id, dto.Amount));
    }
}
