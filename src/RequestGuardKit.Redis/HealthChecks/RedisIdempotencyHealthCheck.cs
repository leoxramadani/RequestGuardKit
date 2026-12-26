using Microsoft.Extensions.Diagnostics.HealthChecks;
using StackExchange.Redis;

namespace RequestGuardKit.Redis;

/// <summary>
/// Health check that verifies the Redis idempotency store is reachable via <c>PING</c>.
/// </summary>
public sealed class RedisIdempotencyHealthCheck(IConnectionMultiplexer connection) : IHealthCheck
{
    private readonly IConnectionMultiplexer _connection = connection;

    /// <inheritdoc />
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var db = _connection.GetDatabase();
            var latency = await db.PingAsync().ConfigureAwait(false);
            return HealthCheckResult.Healthy($"Redis responded to PING in {latency.TotalMilliseconds:F1} ms.");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Redis idempotency store is unreachable.", ex);
        }
    }
}
