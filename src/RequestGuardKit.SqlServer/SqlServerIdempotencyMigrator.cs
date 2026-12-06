using Microsoft.Data.SqlClient;

namespace RequestGuardKit.SqlServer;

/// <summary>
/// Creates the <c>IdempotencyRecords</c> table if it does not already exist.
/// Call once at application startup, or manage the schema with your own
/// migration tooling using the script in <c>docs/sql/create_idempotency_table.sql</c>.
/// </summary>
public static class SqlServerIdempotencyMigrator
{
    private const string CreateTableSql = """
        IF NOT EXISTS (
            SELECT 1 FROM sys.tables WHERE name = 'IdempotencyRecords'
        )
        BEGIN
            CREATE TABLE IdempotencyRecords (
                Id               BIGINT          NOT NULL IDENTITY PRIMARY KEY,
                IdempotencyKey   NVARCHAR(500)   NOT NULL,
                Fingerprint      NVARCHAR(64)    NOT NULL,
                State            NVARCHAR(20)    NOT NULL DEFAULT 'Processing',
                LockToken        NVARCHAR(64)    NULL,
                ResponseJson     NVARCHAR(MAX)   NULL,
                CreatedAt        DATETIMEOFFSET  NOT NULL DEFAULT SYSDATETIMEOFFSET(),
                ExpiresAt        DATETIMEOFFSET  NOT NULL,
                CONSTRAINT UQ_IdempotencyRecords_Key UNIQUE (IdempotencyKey)
            );

            CREATE INDEX IX_IdempotencyRecords_ExpiresAt
                ON IdempotencyRecords (ExpiresAt);
        END
        """;

    /// <summary>Ensures the schema exists in the target database.</summary>
    public static async Task EnsureSchemaAsync(
        string connectionString,
        CancellationToken cancellationToken = default)
    {
        using var conn = new SqlConnection(connectionString);
        await conn.OpenAsync(cancellationToken);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = CreateTableSql;
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }
}
