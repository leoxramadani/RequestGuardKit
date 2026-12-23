using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace RequestGuardKit.SqlServer;

/// <summary>
/// Configuration options for <see cref="SqlServerIdempotencyCleanupService"/>.
/// </summary>
public sealed class SqlServerIdempotencyCleanupOptions
{
    /// <summary>
    /// How often the cleanup job runs. Defaults to 15 minutes.
    /// </summary>
    public TimeSpan CleanupInterval { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Maximum number of expired rows deleted per batch to avoid table locks.
    /// Defaults to 1000.
    /// </summary>
    public int BatchSize { get; set; } = 1000;
}

/// <summary>
/// Background service that periodically deletes expired idempotency records from SQL Server.
/// </summary>
public sealed class SqlServerIdempotencyCleanupService(
    string connectionString,
    IOptions<SqlServerIdempotencyCleanupOptions> options,
    ILogger<SqlServerIdempotencyCleanupService> logger,
    string schemaName = "dbo",
    string tableName = "IdempotencyRecords",
    TimeProvider? timeProvider = null) : BackgroundService
{
    private readonly string _connectionString = connectionString;
    private readonly SqlServerIdempotencyCleanupOptions _options = options.Value;
    private readonly ILogger<SqlServerIdempotencyCleanupService> _logger = logger;
    private readonly string _qualifiedTable = $"[{schemaName}].[{tableName}]";
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_options.CleanupInterval);
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            try
            {
                await PurgeExpiredAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error while cleaning up expired idempotency records from {Table}.", _qualifiedTable);
            }
        }
    }

    internal async Task<int> PurgeExpiredAsync(CancellationToken cancellationToken)
    {
        var totalDeleted = 0;
        var sql = $"DELETE TOP (@BatchSize) FROM {_qualifiedTable} WHERE ExpiresAt <= @Now;";

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        int deleted;
        do
        {
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.Parameters.AddWithValue("@BatchSize", _options.BatchSize);
            command.Parameters.AddWithValue("@Now", _timeProvider.GetUtcNow());

            deleted = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            totalDeleted += deleted;
        }
        while (deleted >= _options.BatchSize && !cancellationToken.IsCancellationRequested);

        if (totalDeleted > 0)
        {
            _logger.LogDebug("Purged {Count} expired idempotency records from {Table}.", totalDeleted, _qualifiedTable);
        }

        return totalDeleted;
    }
}
