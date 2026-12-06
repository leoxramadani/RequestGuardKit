## Idempotency SQL Server – Schema

Run this script manually, or call `SqlServerIdempotencyMigrator.EnsureSchemaAsync(connectionString)` at application startup.

```sql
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
```

### Cleanup expired records

Schedule this as a SQL Agent job or a hosted service:

```sql
DELETE FROM IdempotencyRecords
WHERE ExpiresAt < SYSDATETIMEOFFSET();
```
