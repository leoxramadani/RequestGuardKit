# Release Notes & Project Journey

This document tracks the release notes for each of the four **RequestGuardKit** NuGet packages along with the engineering journey from initial prototype to today.

---

## Our Journey So Far

### 1. Core Abstractions & State Machine (`0.1.0-preview.1`)
- Defined the zero-dependency core contract in `RequestGuardKit.Core`: `IIdempotencyStore`, `IRequestFingerprintProvider`, `IdempotencyRecord`, `CachedResponse`, `IdempotencyOptions`, and `IdempotencyKeyState`.
- Implemented `Sha256RequestFingerprintProvider` (`METHOD:PATH:body`) to prevent key reuse with different payloads (`422 Unprocessable Entity`).
- Built `InMemoryIdempotencyStore` with per-key `SemaphoreSlim` locking for unit testing and single-instance development.

### 2. ASP.NET Core Integration & Storage Providers
- Added `IdempotencyMiddleware` (`app.UseIdempotency()`) and `IdempotencyEndpointFilter` (`.RequireIdempotency()`) in `RequestGuardKit.AspNetCore`, supporting `ConflictBehavior.ReturnConflict` (`409`) and `ConflictBehavior.WaitAndRetry`, plus `X-Idempotency-Replayed: true`.
- Built `RequestGuardKit.Redis` using atomic `SET NX EX` and Lua compare-and-swap scripts with source-generated `System.Text.Json`.
- Built `RequestGuardKit.SqlServer` using a `UNIQUE` index on `IdempotencyKey`, `LockToken`-guarded updates/deletes, Dapper, and `SqlServerIdempotencyMigrator.EnsureSchemaAsync`.

### 3. Sample API, LocalDB & Swagger UI
- Wired `RequestGuardKit.SampleApi` to `.NET 10` OpenAPI (`/openapi/v1.json`) and Swagger UI (`/swagger`), including an `Idempotency-Key` header parameter on `POST` endpoints.
- Added automatic LocalDB database and `IdempotencyRecords` table creation on startup so developers can inspect live inserts immediately.

### 4. CI/CD & NuGet Trusted Publishing
- Set up `.github/workflows/ci.yml` to run unit tests, Testcontainers-based Docker integration tests, and automated NuGet publishing using **OIDC Trusted Publishing** (`NuGet/login@v1`) with `--skip-duplicate`.
- Published the first public preview (`0.1.0-preview.1`) of all four packages to NuGet.org.

### 5. Branding & Opt-In Controller Support (Upcoming Release)
- Designed a custom IT-style logo (`assets/logo.svg` and `assets/icon.png`) featuring a geometric shield guarding JSON `{ }` braces—no text or acronyms—and wired `<PackageIcon>` into all four `.csproj` files.
- Added the `[Idempotent]` attribute (`IdempotentAttribute` + `IdempotentResourceFilter`) in `RequestGuardKit.AspNetCore` for opt-in idempotency on MVC controllers and individual actions without global middleware.

### 6. Pre-Release Hardening & Unification (`0.3.2-preview.1`)
- **Security**: Added `IIdempotencyScopeProvider` for per-user/tenant key isolation, `AllowedResponseHeaders` allowlist (blocking `Set-Cookie` replay), and query-string-aware fingerprinting (`RequestFingerprintContext`).
- **Unified Pipeline**: Replaced the duplicated middleware, resource filter, and endpoint filter with metadata-only `[Idempotent]` / `.RequireIdempotency()`, `IdempotencyMiddleware`, and `IdempotencyExecutor`.
- **Reliability**: Added `LockTimeout` crash-recovery takeover, expiry enforcement in InMemory and SQL Server, `ShouldCache` (releasing on 5xx by default), `MaxResponseBodyBytes`, `ProblemDetails` responses, `Retry-After` on 409s, and `TimeProvider` support.

### 7. Resilience, Observability, Cleanup & Per-Endpoint Overrides (`0.4.0-preview.1`)
- **Resilience**: Added `FailureBehavior` (`FailClosed` vs. `FailOpen`) and `StoreFailureStatusCode` so APIs can either return `503` or gracefully bypass idempotency during a store outage.
- **Observability**: Added `IdempotencyDiagnostics` (`ActivitySource` + `Meter` counters) and `IHealthCheck` implementations for Redis (`RedisIdempotencyHealthCheck`) and SQL Server (`SqlServerIdempotencyHealthCheck`).
- **SQL Server Cleanup**: Added `SqlServerIdempotencyCleanupService` (`IHostedService`) and `AddIdempotencySqlServerCleanup()` for periodic batched deletion of expired rows.
- **Per-Endpoint Overrides**: Added `ExpirationSeconds`, `RequireKey`, and `OnStoreFailure` overrides on `[Idempotent]` and `.RequireIdempotency(...)`.

### 8. OpenAPI Integration & PostgreSQL Provider (`0.5.0-preview.1`)
- **OpenAPI / Swagger**: Added `IdempotencyApiDescriptionProvider` (`IApiDescriptionProvider`) to automatically document the `Idempotency-Key` header and `409`/`422` responses for guarded endpoints.
- **PostgreSQL Provider**: Added `RequestGuardKit.PostgreSql` with `PostgreSqlIdempotencyStore`, `PostgreSqlIdempotencyMigrator`, `PostgreSqlIdempotencyHealthCheck`, and `AddIdempotencyPostgreSql()`.

### `RequestGuardKit.Core`
- **0.1.0-preview.1**
  - Initial preview release with zero external NuGet dependencies (`net10.0`).
  - Added `IIdempotencyStore`, `IRequestFingerprintProvider`, `IdempotencyRecord`, `CachedResponse`, `IdempotencyOptions`, `AcquireResult`, and `IdempotencyKeyState`.
  - Added `Sha256RequestFingerprintProvider` and thread-safe `InMemoryIdempotencyStore`.
- **Unreleased (Next)**
  - Added NuGet package icon (`icon.png`) and removed unused transitive dependencies.
- **0.1.3-preview.1**
  - Added support for .NET 8, 9, and 10.
	
### `RequestGuardKit.AspNetCore`
- **0.1.0-preview.1**
  - Initial preview release (`net10.0`).
  - Added `IdempotencyMiddleware` (`AddIdempotency()`, `UseIdempotency()`), `IdempotencyEndpointFilter` (`.RequireIdempotency()`), response replay (`X-Idempotency-Replayed`), `422` fingerprint mismatch, and `ReturnConflict` / `WaitAndRetry` policies.
- **Unreleased (Next)**
  - Added `[Idempotent]` attribute (`IdempotentAttribute` + `IdempotentResourceFilter`) for opt-in idempotency on MVC controllers and actions without global middleware.
  - Added NuGet package icon (`icon.png`).
- **0.2.1-preview.1**
  - Added idempotent attribute support for MVC controllers and actions without global middleware.
- **0.1.3-preview.1**
  - Added support for .NET 8, 9, and 10.

### `RequestGuardKit.Redis`
- **0.1.0-preview.1**
  - Initial preview release (`net10.0`) backed by `StackExchange.Redis`.
  - Atomic `SET NX EX` acquisition, Lua compare-and-swap scripts for `CompleteAsync` and `ReleaseAsync`, and source-generated `System.Text.Json` serialization.
  - Added `AddIdempotencyRedis(...)` DI registration extensions.
- **Unreleased (Next)**
  - Added NuGet package icon (`icon.png`).
- **0.2.1-preview.1**
  - Added idempotent attribute support for MVC controllers and actions without global middleware.
- **0.1.3-preview.1**
  - Added support for .NET 8, 9, and 10.

### `RequestGuardKit.SqlServer`
- **0.1.0-preview.1**
  - Initial preview release (`net10.0`) backed by `Microsoft.Data.SqlClient` and `Dapper`.
  - Unique-index atomic acquisition (`2627`/`2601` handling), `LockToken`-guarded `CompleteAsync` and `ReleaseAsync`, and source-generated `System.Text.Json` serialization.
  - Added `SqlServerIdempotencyMigrator.EnsureSchemaAsync(...)` and `AddIdempotencySqlServer(...)`.
- **Unreleased (Next)**
  - Added NuGet package icon (`icon.png`).
- **0.2.1-preview.1**
  - Added idempotent attribute support for MVC controllers and actions without global middleware.
- **0.1.3-preview.1**
  - Added support for .NET 8, 9, and 10.
