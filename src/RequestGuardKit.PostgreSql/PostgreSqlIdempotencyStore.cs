using System.Text.Json;
using Dapper;
using Npgsql;
using RequestGuardKit.Core;

namespace RequestGuardKit.PostgreSql;

/// <summary>
/// PostgreSQL-backed idempotency store using <c>INSERT ... ON CONFLICT DO NOTHING</c>
/// and <c>lock_token</c>-guarded state transitions.
/// </summary>
public sealed class PostgreSqlIdempotencyStore(
    string connectionString,
    string schemaName = "public",
    string tableName = "idempotency_records",
    TimeProvider? timeProvider = null) : IIdempotencyStore
{
    private readonly string _connectionString = connectionString;
    private readonly string _qualifiedTable = $"\"{schemaName}\".\"{tableName}\"";
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    private NpgsqlConnection Open() => new(_connectionString);

    /// <inheritdoc/>
    public async Task<(AcquireResult Result, IdempotencyRecord? Existing)> TryAcquireAsync(
        IdempotencyRecord record,
        CancellationToken cancellationToken = default)
    {
        await using var conn = Open();
        await conn.OpenAsync(cancellationToken).ConfigureAwait(false);

        var now = _timeProvider.GetUtcNow();

        var insertSql = $"""
            INSERT INTO {_qualifiedTable}
                (idempotency_key, fingerprint, state, lock_token, lock_expires_at, created_at, expires_at)
            VALUES
                (@Key, @Fingerprint, @State, @LockToken, @LockExpiresAt, @CreatedAt, @ExpiresAt)
            ON CONFLICT (idempotency_key) DO NOTHING;
            """;

        var inserted = await conn.ExecuteAsync(new CommandDefinition(insertSql, new
        {
            record.Key,
            record.Fingerprint,
            State = nameof(IdempotencyKeyState.Processing),
            record.LockToken,
            record.LockExpiresAt,
            record.CreatedAt,
            record.ExpiresAt
        }, cancellationToken: cancellationToken)).ConfigureAwait(false);

        if (inserted == 1)
            return (AcquireResult.Acquired, null);

        var selectSql = $"""
            SELECT idempotency_key AS Key,
                   fingerprint     AS Fingerprint,
                   state           AS State,
                   lock_token      AS LockToken,
                   lock_expires_at AS LockExpiresAt,
                   created_at      AS CreatedAt,
                   expires_at      AS ExpiresAt,
                   response_json   AS ResponseJson
            FROM   {_qualifiedTable}
            WHERE  idempotency_key = @Key;
            """;

        var row = await conn.QuerySingleOrDefaultAsync<IdempotencyRecordRow>(
            new CommandDefinition(selectSql, new { record.Key }, cancellationToken: cancellationToken)).ConfigureAwait(false);

        if (row is null)
            return (AcquireResult.Conflict, null);

        if (row.ExpiresAt <= now)
        {
            var deleteSql = $"DELETE FROM {_qualifiedTable} WHERE idempotency_key = @Key AND expires_at <= @Now;";
            await conn.ExecuteAsync(new CommandDefinition(deleteSql, new { record.Key, Now = now }, cancellationToken: cancellationToken)).ConfigureAwait(false);

            var reInserted = await conn.ExecuteAsync(new CommandDefinition(insertSql, new
            {
                record.Key,
                record.Fingerprint,
                State = nameof(IdempotencyKeyState.Processing),
                record.LockToken,
                record.LockExpiresAt,
                record.CreatedAt,
                record.ExpiresAt
            }, cancellationToken: cancellationToken)).ConfigureAwait(false);

            return reInserted == 1
                ? (AcquireResult.Acquired, null)
                : (AcquireResult.Conflict, null);
        }

        if (!string.Equals(row.Fingerprint, record.Fingerprint, StringComparison.Ordinal))
            return (AcquireResult.FingerprintMismatch, null);

        if (string.Equals(row.State, nameof(IdempotencyKeyState.Completed), StringComparison.Ordinal)
            && !string.IsNullOrEmpty(row.ResponseJson))
        {
            var cached = JsonSerializer.Deserialize<CachedResponse>(row.ResponseJson);
            return (AcquireResult.Completed, new IdempotencyRecord
            {
                Key = row.Key,
                Fingerprint = row.Fingerprint,
                State = IdempotencyKeyState.Completed,
                CreatedAt = row.CreatedAt,
                ExpiresAt = row.ExpiresAt,
                Response = cached
            });
        }

        if (row.LockExpiresAt is not null && row.LockExpiresAt <= now)
        {
            var takeoverSql = $"""
                UPDATE {_qualifiedTable}
                SET    lock_token = @LockToken,
                       lock_expires_at = @LockExpiresAt
                WHERE  idempotency_key = @Key
                  AND  state = @ProcessingState
                  AND  lock_expires_at <= @Now;
                """;

            var taken = await conn.ExecuteAsync(new CommandDefinition(takeoverSql, new
            {
                record.Key,
                record.LockToken,
                record.LockExpiresAt,
                ProcessingState = nameof(IdempotencyKeyState.Processing),
                Now = now
            }, cancellationToken: cancellationToken)).ConfigureAwait(false);

            if (taken == 1)
                return (AcquireResult.Acquired, null);
        }

        return (AcquireResult.Conflict, null);
    }

    /// <inheritdoc/>
    public async Task CompleteAsync(
        string key,
        string lockToken,
        CachedResponse response,
        CancellationToken cancellationToken = default)
    {
        await using var conn = Open();
        await conn.OpenAsync(cancellationToken).ConfigureAwait(false);

        var responseJson = JsonSerializer.Serialize(response);
        var sql = $"""
            UPDATE {_qualifiedTable}
            SET    state = @CompletedState,
                   response_json = @ResponseJson
            WHERE  idempotency_key = @Key
              AND  lock_token = @LockToken;
            """;

        await conn.ExecuteAsync(new CommandDefinition(sql, new
        {
            Key = key,
            LockToken = lockToken,
            CompletedState = nameof(IdempotencyKeyState.Completed),
            ResponseJson = responseJson
        }, cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task ReleaseAsync(
        string key,
        string lockToken,
        CancellationToken cancellationToken = default)
    {
        await using var conn = Open();
        await conn.OpenAsync(cancellationToken).ConfigureAwait(false);

        var sql = $"""
            DELETE FROM {_qualifiedTable}
            WHERE  idempotency_key = @Key
              AND  lock_token = @LockToken
              AND  state = @ProcessingState;
            """;

        await conn.ExecuteAsync(new CommandDefinition(sql, new
        {
            Key = key,
            LockToken = lockToken,
            ProcessingState = nameof(IdempotencyKeyState.Processing)
        }, cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<IdempotencyRecord?> GetAsync(
        string key,
        CancellationToken cancellationToken = default)
    {
        await using var conn = Open();
        await conn.OpenAsync(cancellationToken).ConfigureAwait(false);

        var sql = $"""
            SELECT idempotency_key AS Key,
                   fingerprint     AS Fingerprint,
                   state           AS State,
                   lock_token      AS LockToken,
                   lock_expires_at AS LockExpiresAt,
                   created_at      AS CreatedAt,
                   expires_at      AS ExpiresAt,
                   response_json   AS ResponseJson
            FROM   {_qualifiedTable}
            WHERE  idempotency_key = @Key;
            """;

        var row = await conn.QuerySingleOrDefaultAsync<IdempotencyRecordRow>(
            new CommandDefinition(sql, new { Key = key }, cancellationToken: cancellationToken)).ConfigureAwait(false);

        if (row is null)
            return null;

        return new IdempotencyRecord
        {
            Key = row.Key,
            Fingerprint = row.Fingerprint,
            State = Enum.Parse<IdempotencyKeyState>(row.State),
            LockToken = row.LockToken,
            LockExpiresAt = row.LockExpiresAt,
            CreatedAt = row.CreatedAt,
            ExpiresAt = row.ExpiresAt,
            Response = string.IsNullOrEmpty(row.ResponseJson)
                ? null
                : JsonSerializer.Deserialize<CachedResponse>(row.ResponseJson)
        };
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
    }
}
