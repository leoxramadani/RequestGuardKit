using Npgsql;

namespace RequestGuardKit.PostgreSql;

/// <summary>
/// Creates the PostgreSQL idempotency table and expiration index if they do not exist.
/// </summary>
public static class PostgreSqlIdempotencyMigrator
{
    /// <summary>
    /// Ensures the idempotency table and index exist in the target PostgreSQL database.
    /// </summary>
    public static async Task EnsureSchemaAsync(
        string connectionString,
        string schemaName = "public",
        string tableName = "idempotency_records",
        CancellationToken cancellationToken = default)
    {
        var qualifiedTable = $"\"{schemaName}\".\"{tableName}\"";
        var indexName = $"ix_{tableName}_expires_at";

        var sql = $"""
            CREATE TABLE IF NOT EXISTS {qualifiedTable} (
                idempotency_key VARCHAR(500) NOT NULL PRIMARY KEY,
                fingerprint     VARCHAR(128) NOT NULL,
                state           VARCHAR(32)  NOT NULL,
                lock_token      VARCHAR(64)  NULL,
                lock_expires_at TIMESTAMPTZ  NULL,
                created_at      TIMESTAMPTZ  NOT NULL,
                expires_at      TIMESTAMPTZ  NOT NULL,
                response_json   TEXT         NULL
            );

            CREATE INDEX IF NOT EXISTS "{indexName}"
                ON {qualifiedTable} (expires_at);
            """;

        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
}
