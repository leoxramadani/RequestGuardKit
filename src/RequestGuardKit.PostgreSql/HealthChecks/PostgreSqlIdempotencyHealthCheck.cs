using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace RequestGuardKit.PostgreSql;

/// <summary>
/// Health check that verifies the PostgreSQL idempotency store is reachable.
/// </summary>
public sealed class PostgreSqlIdempotencyHealthCheck(string connectionString) : IHealthCheck
{
    private readonly string _connectionString = connectionString;

    /// <inheritdoc />
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT 1;";
            await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            return HealthCheckResult.Healthy("PostgreSQL idempotency store is reachable.");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("PostgreSQL idempotency store is unreachable.", ex);
        }
    }
}
