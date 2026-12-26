# Changelog

All notable changes to RequestGuardKit are documented in this file.
The format follows [Keep a Changelog](https://keepachangelog.com/en/1.0.0/).
This project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.5.0-preview.1] – 2026-12-26

### Added
- **OpenAPI / Swagger Integration**: `IdempotencyApiDescriptionProvider` (`IApiDescriptionProvider`) automatically documents the `Idempotency-Key` header parameter and `409` / `422` `ProblemDetails` responses on guarded endpoints
- **PostgreSQL Provider** (`RequestGuardKit.PostgreSql`): `PostgreSqlIdempotencyStore` (`INSERT ... ON CONFLICT DO NOTHING` + Dapper), `PostgreSqlIdempotencyMigrator.EnsureSchemaAsync`, `PostgreSqlIdempotencyHealthCheck`, and `AddIdempotencyPostgreSql()`

## [0.4.0-preview.1] – 2026-12-23

### Added
- **Resilience**: `FailureBehavior` (`FailClosed` / `FailOpen`), `IdempotencyOptions.OnStoreFailure`, and `IdempotencyOptions.StoreFailureStatusCode` (default `503`) to control behavior when the idempotency store is unreachable
- **Observability**: `IdempotencyDiagnostics` with OpenTelemetry-compatible `ActivitySource` (`"RequestGuardKit"`) and `Meter` (`idempotency.hits`, `idempotency.misses`, `idempotency.conflicts`, `idempotency.fingerprint_mismatches`, `idempotency.store.errors`)
- **Health Checks**: `RedisIdempotencyHealthCheck` (`PING`) and `SqlServerIdempotencyHealthCheck` (`SELECT 1`)
- **SQL Server Background Cleanup**: `SqlServerIdempotencyCleanupService` (`BackgroundService`), `SqlServerIdempotencyCleanupOptions`, and `AddIdempotencySqlServerCleanup()` for batched deletion of expired records
- **Per-Endpoint Overrides**: `ExpirationSeconds`, `RequireKey`, and `OnStoreFailure` properties on `[Idempotent]` plus `RequireIdempotency(Action<IdempotentAttribute>)` overloads for minimal APIs and route groups

## [0.3.2-preview.1] – 2026-12-15

### Added
- Key scoping via `IIdempotencyScopeProvider` (`DefaultIdempotencyScopeProvider` scopes by authenticated user ID) to prevent cross-user response leaks
- Response header allowlist (`IdempotencyOptions.AllowedResponseHeaders`) so sensitive headers like `Set-Cookie` are never replayed
- `LockTimeout` (`IdempotencyOptions.LockTimeout`, default 30s) and `LockExpiresAt` for crash-recovery key takeover across InMemory, Redis, and SQL Server stores
- `RequireKey`, `MaxKeyLength` (400 Bad Request on missing or >500 char keys), `NormalizeKeys`, `ApplyGlobally`, `ShouldCache`, and `MaxResponseBodyBytes` options
- `IdempotencyExecutor` unifying middleware, `[Idempotent]`, and `.RequireIdempotency()` via endpoint metadata
- `Retry-After` header on `409 Conflict` responses and RFC 7807 `ProblemDetails` for all error responses (`400`, `409`, `422`)
- `ConfigurationOptions` overload and configurable `keyPrefix` for `AddIdempotencyRedis()` (`TryAddSingleton<IConnectionMultiplexer>`)
- Configurable `schemaName`/`tableName` and `DeleteExpiredAsync` for `SqlServerIdempotencyStore` and `SqlServerIdempotencyMigrator`
- `TimeProvider` support for testability across stores and executor

### Changed
- **Breaking**: `IRequestFingerprintProvider.ComputeAsync` now takes `RequestFingerprintContext` (including `QueryString`)
- `[Idempotent]` and `.RequireIdempotency()` now attach endpoint metadata handled by `IdempotencyMiddleware` (removed `IdempotencyEndpointFilter` and `IdempotentResourceFilter`)
- `AddIdempotency()` now uses `AddOptions<IdempotencyOptions>().Configure(...).Validate(...).ValidateOnStart()`
- `WaitAndRetry` now re-acquires the key if the previous owner released it
- `CompleteAsync` failures are logged without failing the HTTP response; 5xx responses release the key by default

### Removed
- Unused `IdempotencyKeyState.Failed` enum value
- `IdempotencyEndpointFilter` (replaced by metadata + `IdempotencyMiddleware`)



## [0.3.1-preview.1] – 2026-12-13

## Fixed
- CI.yml changes for GitHub Actions and CodeQL fixes and code improvements.


## [0.3.0-preview.1] – 2026-12-12

###  Added
- Support for .NET 8, 9, and 10 in all four packages (`RequestGuardKit.Core`, `RequestGuardKit.AspNetCore`, `RequestGuardKit.Redis`, `RequestGuardKit.SqlServer`)


## [0.2.0-preview.1] – 2026-12-11

### Added
- `[Idempotent]` attribute (`IdempotentAttribute` + `IdempotentResourceFilter`) for opt-in idempotency on MVC controllers and action methods without global middleware
- Unit tests for `[Idempotent]` (`IdempotentAttributeTests`)
- Frontend tips and tricks for idempotency key management and creation in `docs/frontend.md`



## [0.1.1-preview.1] – 2026-12-11

### Added
- `InMemoryIdempotencyStore` for unit testing and single-instance development
- `Sha256RequestFingerprintProvider` using SHA-256 over `METHOD:PATH:body`
- `IdempotencyMiddleware` for global pipeline integration
- `IdempotencyEndpointFilter` and `.RequireIdempotency()` extension for per-endpoint control
- `AddIdempotency()` and `UseIdempotency()` service registration helpers
- `RedisIdempotencyStore` with atomic `SET NX` and Lua compare-and-swap
- `SqlServerIdempotencyStore` with unique-index atomicity and `SqlServerIdempotencyMigrator`
- Configurable `ConflictBehavior` (return 409 or wait-and-retry)
- `X-Idempotency-Replayed` header on replayed responses
- xUnit unit tests for Core and ASP.NET Core integration
- Testcontainers-based integration tests for Redis
- Sample minimal API (`RequestGuardKit.SampleApi`)
- GitHub Actions CI pipeline (build → unit tests → integration tests → NuGet publish)
- Architecture and failure-scenarios documentation
