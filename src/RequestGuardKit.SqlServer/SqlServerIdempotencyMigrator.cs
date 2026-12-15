using Microsoft.Data.SqlClient;

namespace RequestGuardKit.SqlServer;

/// <summary>
/// Creates the idempotency table if it does not already exist.
/// Call once at application startup, or manage the schema with your own
/// migration tooling.
/// </summary>
public static class SqlServerIdempotencyMigrator
{
    /// <summary>Ensures the schema exists in the target database.</summary>
    public static async Task EnsureSchemaAsync(
        string connectionString,
        string schemaName = "dbo",
        string tableName = "IdempotencyRecords",
        CancellationToken cancellationToken = default)
    {
        var createTableSql = $"""
            IF NOT EXISTS (
                SELECT 1 FROM sys.tables t
                INNER JOIN sys.schemas s ON t.schema_id = s.schema_id
                WHERE s.name = '{schemaName}' AND t.name = '{tableName}'
            )
            BEGIN
                CREATE TABLE [{schemaName}].[{tableName}] (
                    Id               BIGINT          NOT NULL IDENTITY PRIMARY KEY,
                    IdempotencyKey   NVARCHAR(500)   NOT NULL,
                    Fingerprint      NVARCHAR(64)    NOT NULL,
                    State            NVARCHAR(20)    NOT NULL DEFAULT 'Processing',
                    LockToken        NVARCHAR(64)    NULL,
                    LockExpiresAt    DATETIMEOFFSET  NULL,
                    ResponseJson     NVARCHAR(MAX)   NULL,
                    CreatedAt        DATETIMEOFFSET  NOT NULL DEFAULT SYSDATETIMEOFFSET(),
                    ExpiresAt        DATETIMEOFFSET  NOT NULL,
                    CONSTRAINT [UQ_{tableName}_Key] UNIQUE (IdempotencyKey)
                );

                CREATE INDEX [IX_{tableName}_ExpiresAt]
                    ON [{schemaName}].[{tableName}] (ExpiresAt);
            END
            """;

        using var conn = new SqlConnection(connectionString);
        await conn.OpenAsync(cancellationToken);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = createTableSql;
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }
}
