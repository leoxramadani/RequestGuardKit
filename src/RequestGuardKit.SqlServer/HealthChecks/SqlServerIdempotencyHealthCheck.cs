using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace RequestGuardKit.SqlServer;

/// <summary>
/// Health check that verifies the SQL Server idempotency store is reachable.
/// </summary>
public sealed class SqlServerIdempotencyHealthCheck(string connectionString) : IHealthCheck
{
    private readonly string _connectionString = connectionString;

    /// <inheritdoc />
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT 1;";
            await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            return HealthCheckResult.Healthy("SQL Server idempotency store is reachable.");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("SQL Server idempotency store is unreachable.", ex);
        }
    }
}
