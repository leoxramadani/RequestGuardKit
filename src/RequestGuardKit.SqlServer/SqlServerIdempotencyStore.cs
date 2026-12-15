using System.Text.Json;
using Dapper;
using Microsoft.Data.SqlClient;
using RequestGuardKit.Core;

namespace RequestGuardKit.SqlServer;

/// <summary>
/// SQL Server-backed idempotency store.
/// <para>
/// Uses a unique index on <c>(IdempotencyKey)</c> combined with SQL's
/// optimistic concurrency to ensure only one concurrent caller acquires
/// a given key. State transitions are protected by a <c>LockToken</c>
/// column to guard against stale writers.
/// </para>
/// </summary>
public sealed class SqlServerIdempotencyStore(
    string connectionString,
    string schemaName = "dbo",
    string tableName = "IdempotencyRecords",
    TimeProvider? timeProvider = null) : IIdempotencyStore
{
    private readonly string _connectionString = connectionString;
    private readonly string _qualifiedTable = $"[{schemaName}].[{tableName}]";
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    private SqlConnection Open() => new(_connectionString);

    /// <inheritdoc/>
    public async Task<(AcquireResult Result, IdempotencyRecord? Existing)> TryAcquireAsync(
        IdempotencyRecord record,
        CancellationToken cancellationToken = default)
    {
        using var conn = Open();
        await conn.OpenAsync(cancellationToken);

        var now = _timeProvider.GetUtcNow();

        var insertSql = $"""
            INSERT INTO {_qualifiedTable}
                (IdempotencyKey, Fingerprint, State, LockToken, LockExpiresAt, CreatedAt, ExpiresAt)
            VALUES
                (@Key, @Fingerprint, @State, @LockToken, @LockExpiresAt, @CreatedAt, @ExpiresAt)
            """;

        try
        {
            await conn.ExecuteAsync(new CommandDefinition(insertSql, new
            {
                record.Key,
                record.Fingerprint,
                State = nameof(IdempotencyKeyState.Processing),
                record.LockToken,
                record.LockExpiresAt,
                record.CreatedAt,
                record.ExpiresAt
            }, cancellationToken: cancellationToken));

            return (AcquireResult.Acquired, null);
        }
        catch (SqlException ex) when (ex.Number == 2627 || ex.Number == 2601)
        {
            // Unique constraint violation — key already exists
        }

        var selectSql = $"""
            SELECT IdempotencyKey AS [Key], Fingerprint, State, LockToken, LockExpiresAt,
                   CreatedAt, ExpiresAt, ResponseJson
            FROM   {_qualifiedTable}
            WHERE  IdempotencyKey = @Key
            """;

        var row = await conn.QuerySingleOrDefaultAsync<IdempotencyRecordRow>(
            new CommandDefinition(selectSql, new { record.Key }, cancellationToken: cancellationToken));

        if (row is null)
            return (AcquireResult.Conflict, null);

        // If expired, delete and re-acquire
        if (row.ExpiresAt <= now)
        {
            var deleteExpiredSql = $"""
                DELETE FROM {_qualifiedTable}
                WHERE  IdempotencyKey = @Key AND ExpiresAt <= @Now
                """;
            await conn.ExecuteAsync(new CommandDefinition(
                deleteExpiredSql,
                new { record.Key, Now = now },
                cancellationToken: cancellationToken));

            try
            {
                await conn.ExecuteAsync(new CommandDefinition(insertSql, new
                {
                    record.Key,
                    record.Fingerprint,
                    State = nameof(IdempotencyKeyState.Processing),
                    record.LockToken,
                    record.LockExpiresAt,
                    record.CreatedAt,
                    record.ExpiresAt
                }, cancellationToken: cancellationToken));

                return (AcquireResult.Acquired, null);
            }
            catch (SqlException ex) when (ex.Number == 2627 || ex.Number == 2601)
            {
                return (AcquireResult.Conflict, null);
            }
        }

        if (!string.Equals(row.Fingerprint, record.Fingerprint,
                StringComparison.OrdinalIgnoreCase))
            return (AcquireResult.FingerprintMismatch, row.ToDomain());

        if (row.State == nameof(IdempotencyKeyState.Completed))
            return (AcquireResult.Completed, row.ToDomain());

        // Processing: check if lock has timed out (crash recovery)
        if (row.LockExpiresAt.HasValue && row.LockExpiresAt.Value <= now)
        {
            var takeoverSql = $"""
                UPDATE {_qualifiedTable}
                SET    LockToken = @NewLockToken,
                       LockExpiresAt = @NewLockExpiresAt,
                       CreatedAt = @CreatedAt,
                       ExpiresAt = @ExpiresAt
                WHERE  IdempotencyKey = @Key
                  AND  LockToken = @OldLockToken
                  AND  State = @Processing
                """;

            var affected = await conn.ExecuteAsync(new CommandDefinition(takeoverSql, new
            {
                NewLockToken = record.LockToken,
                NewLockExpiresAt = record.LockExpiresAt,
                record.CreatedAt,
                record.ExpiresAt,
                record.Key,
                OldLockToken = row.LockToken,
                Processing = nameof(IdempotencyKeyState.Processing)
            }, cancellationToken: cancellationToken));

            if (affected == 1)
                return (AcquireResult.Acquired, null);
        }

        return (AcquireResult.Conflict, row.ToDomain());
    }

    /// <inheritdoc/>
    public async Task CompleteAsync(
        string key,
        string lockToken,
        CachedResponse response,
        CancellationToken cancellationToken = default)
    {
        using var conn = Open();
        await conn.OpenAsync(cancellationToken);

        var responseJson = JsonSerializer.Serialize(
            response, SqlServerSerializerContext.Default.CachedResponse);

        var sql = $"""
            UPDATE {_qualifiedTable}
            SET    State = @Completed, ResponseJson = @ResponseJson
            WHERE  IdempotencyKey = @Key AND LockToken = @LockToken
            """;

        await conn.ExecuteAsync(new CommandDefinition(sql, new
        {
            Completed = nameof(IdempotencyKeyState.Completed),
            ResponseJson = responseJson,
            Key = key,
            LockToken = lockToken
        }, cancellationToken: cancellationToken));
    }

    /// <inheritdoc/>
    public async Task ReleaseAsync(
        string key,
        string lockToken,
        CancellationToken cancellationToken = default)
    {
        using var conn = Open();
        await conn.OpenAsync(cancellationToken);

        var sql = $"""
            DELETE FROM {_qualifiedTable}
            WHERE  IdempotencyKey = @Key AND LockToken = @LockToken
            """;

        await conn.ExecuteAsync(new CommandDefinition(
            sql,
            new { Key = key, LockToken = lockToken },
            cancellationToken: cancellationToken));
    }

    /// <inheritdoc/>
    public async Task<IdempotencyRecord?> GetAsync(
        string key,
        CancellationToken cancellationToken = default)
    {
        using var conn = Open();
        await conn.OpenAsync(cancellationToken);

        var sql = $"""
            SELECT IdempotencyKey AS [Key], Fingerprint, State, LockToken, LockExpiresAt,
                   CreatedAt, ExpiresAt, ResponseJson
            FROM   {_qualifiedTable}
            WHERE  IdempotencyKey = @Key AND ExpiresAt > @Now
            """;

        var row = await conn.QuerySingleOrDefaultAsync<IdempotencyRecordRow>(
            new CommandDefinition(sql, new { Key = key, Now = _timeProvider.GetUtcNow() }, cancellationToken: cancellationToken));

        return row?.ToDomain();
    }

    /// <summary>
    /// Deletes up to <paramref name="batchSize"/> expired records from the table.
    /// </summary>
    public async Task<int> DeleteExpiredAsync(
        int batchSize = 1000,
        CancellationToken cancellationToken = default)
    {
        using var conn = Open();
        await conn.OpenAsync(cancellationToken);

        var sql = $"""
            DELETE TOP (@BatchSize) FROM {_qualifiedTable}
            WHERE  ExpiresAt <= @Now
            """;

        return await conn.ExecuteAsync(new CommandDefinition(
            sql,
            new { BatchSize = batchSize, Now = _timeProvider.GetUtcNow() },
            cancellationToken: cancellationToken));
    }

    private sealed class IdempotencyRecordRow
    {
        public string Key { get; set; } = string.Empty;
        public string Fingerprint { get; set; } = string.Empty;
        public string State { get; set; } = string.Empty;
        public string? LockToken { get; set; }
        public DateTimeOffset? LockExpiresAt { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset ExpiresAt { get; set; }
        public string? ResponseJson { get; set; }

        public IdempotencyRecord ToDomain()
        {
            var state = Enum.TryParse<IdempotencyKeyState>(State, out var s)
                ? s
                : IdempotencyKeyState.Processing;

            CachedResponse? response = null;
            if (!string.IsNullOrEmpty(ResponseJson))
                response = JsonSerializer.Deserialize(
                    ResponseJson,
                    SqlServerSerializerContext.Default.CachedResponse);

            return new IdempotencyRecord
            {
                Key = Key,
                Fingerprint = Fingerprint,
                LockToken = LockToken,
                LockExpiresAt = LockExpiresAt,
                State = state,
                Response = response,
                CreatedAt = CreatedAt,
                ExpiresAt = ExpiresAt
            };
        }
    }
}
