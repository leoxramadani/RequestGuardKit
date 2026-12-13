using System.Data;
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
/// <para>
/// <b>Schema:</b> Call <see cref="SqlServerIdempotencyMigrator.EnsureSchemaAsync"/>
/// once at application startup (or use your own migration tool with the script in
/// <c>docs/sql/create_idempotency_table.sql</c>).
/// </para>
/// </summary>
public sealed class SqlServerIdempotencyStore(string connectionString) : IIdempotencyStore
{
    private readonly string _connectionString = connectionString;

    private SqlConnection Open() => new(_connectionString);

    /// <summary>
    /// Attempts to acquire an idempotency key for processing.
    /// </summary>
    /// <param name="record"></param>
    /// <param name="cancellationToken"></param>
    /// <returns></returns>
    public async Task<(AcquireResult Result, IdempotencyRecord? Existing)> TryAcquireAsync(
        IdempotencyRecord record,
        CancellationToken cancellationToken = default)
    {
        using var conn = Open();
        await conn.OpenAsync(cancellationToken);

        // Attempt an INSERT; unique index on IdempotencyKey prevents duplicates
        const string insertSql = """
            INSERT INTO IdempotencyRecords
                (IdempotencyKey, Fingerprint, State, LockToken, CreatedAt, ExpiresAt)
            VALUES
                (@Key, @Fingerprint, @State, @LockToken, @CreatedAt, @ExpiresAt)
            """;

        try
        {
            await conn.ExecuteAsync(insertSql, new
            {
                record.Key,
                record.Fingerprint,
                State = IdempotencyKeyState.Processing.ToString(),
                record.LockToken,
                record.CreatedAt,
                record.ExpiresAt
            });

            return (AcquireResult.Acquired, null);
        }
        catch (SqlException ex) when (ex.Number == 2627 || ex.Number == 2601)
        {
            // Unique constraint violation — key already exists
        }

        // Read the existing record
        const string selectSql = """
            SELECT IdempotencyKey AS [Key], Fingerprint, State, LockToken,
                   CreatedAt, ExpiresAt, ResponseJson
            FROM   IdempotencyRecords
            WHERE  IdempotencyKey = @Key
            """;

        var row = await conn.QuerySingleOrDefaultAsync<IdempotencyRecordRow>(
            selectSql, new { record.Key });

        if (row is null)
            return (AcquireResult.Conflict, null);

        if (!string.Equals(row.Fingerprint, record.Fingerprint,
                StringComparison.OrdinalIgnoreCase))
            return (AcquireResult.FingerprintMismatch, row.ToDomain());

        if (row.State == nameof(IdempotencyKeyState.Completed))
            return (AcquireResult.Completed, row.ToDomain());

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

        const string sql = """
            UPDATE IdempotencyRecords
            SET    State = @Completed, ResponseJson = @ResponseJson
            WHERE  IdempotencyKey = @Key AND LockToken = @LockToken
            """;

        await conn.ExecuteAsync(sql, new
        {
            Completed = IdempotencyKeyState.Completed.ToString(),
            ResponseJson = responseJson,
            Key = key,
            LockToken = lockToken
        });
    }

    /// <inheritdoc/>
    public async Task ReleaseAsync(
        string key,
        string lockToken,
        CancellationToken cancellationToken = default)
    {
        using var conn = Open();
        await conn.OpenAsync(cancellationToken);

        const string sql = """
            DELETE FROM IdempotencyRecords
            WHERE  IdempotencyKey = @Key AND LockToken = @LockToken
            """;

        await conn.ExecuteAsync(sql, new { Key = key, LockToken = lockToken });
    }

    /// <inheritdoc/>
    public async Task<IdempotencyRecord?> GetAsync(
        string key,
        CancellationToken cancellationToken = default)
    {
        using var conn = Open();
        await conn.OpenAsync(cancellationToken);

        const string sql = """
            SELECT IdempotencyKey AS [Key], Fingerprint, State, LockToken,
                   CreatedAt, ExpiresAt, ResponseJson
            FROM   IdempotencyRecords
            WHERE  IdempotencyKey = @Key
            """;

        var row = await conn.QuerySingleOrDefaultAsync<IdempotencyRecordRow>(
            sql, new { Key = key });

        return row?.ToDomain();
    }

    // -------------------------------------------------------------------------
    // Internal DTO used for Dapper mapping
    // -------------------------------------------------------------------------

    private sealed class IdempotencyRecordRow
    {
        public string Key { get; set; } = string.Empty;
        public string Fingerprint { get; set; } = string.Empty;
        public string State { get; set; } = string.Empty;
        public string? LockToken { get; set; }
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
                State = state,
                Response = response,
                CreatedAt = CreatedAt,
                ExpiresAt = ExpiresAt
            };
        }
    }
}
