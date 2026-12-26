# RequestGuardKit

**Simple, professionally engineered idempotency for ASP.NET Core APIs.**

![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet)
![.NET 9](https://img.shields.io/badge/.NET-9.0-512BD4?logo=dotnet)
![.NET 8](https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet)
[![NuGet](https://img.shields.io/nuget/v/RequestGuardKit.AspNetCore.svg)](https://www.nuget.org/packages/RequestGuardKit.AspNetCore)
![Repository Status](https://img.shields.io/badge/repository-active-brightgreen)
[![CI](https://github.com/leoxramadani/RequestGuardKit/actions/workflows/ci.yml/badge.svg)](https://github.com/LeoTr/RequestGuardKit/actions)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)
[![NuGet](https://img.shields.io/nuget/v/RequestGuardKit)](https://www.nuget.org/packages/RequestGuardKit.AspNetCore/0.1.0-preview.1)
[![Downloads](https://img.shields.io/nuget/dt/RequestGuardKit)](https://www.nuget.org/packages/RequestGuardKit.AspNetCore/0.1.0-preview.1)
[![License](https://img.shields.io/github/license/leoxramadani/RequestGuardKit)](LICENSE)
[![Last Commit](https://img.shields.io/github/last-commit/leoxramadani/RequestGuardKit)](https://github.com/leoxramadani/RequestGuardKit/commits/main)
---

## The problem

A frontend sends a POST request to create an order. The server processes it successfully, but the network drops before the response arrives. The client retries — and now you have **two orders**.

RequestGuardKit solves this by letting clients attach an `Idempotency-Key` header. The server stores the result of the first successful request and **replays it** on any subsequent retry with the same key.

```
POST /api/orders
Idempotency-Key: 8f12a5c4-1234-4567-9876-123456789abc
Content-Type: application/json

{ "productId": 123, "quantity": 2 }
```

---

## Features

- `Idempotency-Key` HTTP header support
- Unified `IdempotencyMiddleware` (`UseIdempotency()`) supporting global mode (`ApplyGlobally = true`) or opt-in endpoint metadata (`[Idempotent]` and `.RequireIdempotency()`) with per-endpoint overrides (`ExpirationSeconds`, `RequireKey`, `OnStoreFailure`)
- Per-user/tenant key scoping (`IIdempotencyScopeProvider`) and response header allowlist (`AllowedResponseHeaders`)
- Request fingerprinting (SHA-256 over method, path, query string, and body) to block key reuse with different payloads
- **Resilience**: Configurable `FailureBehavior` (`FailClosed` 503 vs. `FailOpen`) when the store is unavailable
- **Observability**: Built-in OpenTelemetry `ActivitySource` and `Meter` (`IdempotencyDiagnostics`) plus `IHealthCheck` implementations for Redis, SQL Server, and PostgreSQL
- **OpenAPI / Swagger**: Automatic `Idempotency-Key` header parameter and `409`/`422` response documentation via `IdempotencyApiDescriptionProvider`
- **Redis** storage provider (atomic `SET NX` + Lua compare-and-swap)
- **SQL Server** storage provider (unique index + Dapper + optional `SqlServerIdempotencyCleanupService` background purge)
- **PostgreSQL** storage provider (`INSERT ... ON CONFLICT DO NOTHING` + Npgsql + Dapper)
- **In-memory** provider (unit testing / single-instance dev)
- Configurable TTL, conflict behavior (409 or wait-and-retry), and status codes
- Response replay with `X-Idempotency-Replayed` header
- Full xUnit test suite + Testcontainers integration tests

---

## Installation

```bash
# Core abstractions (required)
dotnet add package RequestGuardKit.Core

# ASP.NET Core integration (required)
dotnet add package RequestGuardKit.AspNetCore

# Pick one storage provider:
dotnet add package RequestGuardKit.Redis       # Redis
dotnet add package RequestGuardKit.SqlServer   # SQL Server
```

---

## Quick start

### Option A — Global middleware

```csharp
// Program.cs
builder.Services.AddIdempotency(options =>
{
    options.HeaderName        = "Idempotency-Key";
    options.DefaultExpiration  = TimeSpan.FromHours(24);
    options.OnConflict         = ConflictBehavior.WaitAndRetry;
});

// Choose a provider:
builder.Services.AddIdempotencyRedis("localhost:6379");
// or:
// builder.Services.AddIdempotencySqlServer(connectionString);

var app = builder.Build();
app.UseIdempotency();  // applies to all POST, PUT, PATCH
```

### Option B — Per-endpoint filter (Minimal APIs)

```csharp
app.MapPost("/api/orders", CreateOrder)
   .RequireIdempotency();  // only this endpoint is guarded
```

### Option C — `[Idempotent]` attribute (MVC Controllers)

Use `[Idempotent]` on a controller class or specific action method when you want opt-in idempotency without calling `app.UseIdempotency()`:

```csharp
[ApiController]
[Route("api/orders")]
public class OrdersController : ControllerBase
{
    [HttpPost]
    [Idempotent] // Only this action is guarded
    public IActionResult CreateOrder([FromBody] CreateOrderRequest request)
    {
        return Created($"/api/orders/{id}", order);
    }
}
```

### SQL Server schema

Call once at startup:

```csharp
await SqlServerIdempotencyMigrator.EnsureSchemaAsync(connectionString);
```

Or apply the SQL script manually: [`docs/sql/create_idempotency_table.md`](docs/sql/create_idempotency_table.md)

---

## Guarantees and limitations

| Scenario | Behavior |
|---|---|
| Same key, same payload, completed | Replay stored response |
| Same key, same payload, in-progress | 409 Conflict (or wait-and-retry) |
| Same key, **different** payload | 422 Unprocessable Entity |
| No `Idempotency-Key` header | Pass-through (no idempotency applied) |
| App crash before `CompleteAsync` | Key stays **Processing** until TTL; client gets 409 |

> **Crash-safety limitation**: If the application commits a business operation (e.g., SQL order INSERT) and then crashes before recording the idempotency result, a client retry may re-execute the operation. Design your business logic to be idempotent at the database layer too (e.g., unique constraint on a client-supplied reference ID).

See [`docs/failure-scenarios.md`](docs/failure-scenarios.md) for a full analysis.

---

## Frontend integration

See [`docs/frontend.md`](docs/frontend.md) for tips on generating and reusing idempotency keys in your frontend code.

---

## Architecture

See [`docs/architecture.md`](docs/architecture.md) and [`docs/release-notes.md`](docs/release-notes.md).

---

## Running locally

```bash
# Start Redis + SQL Server
docker compose up -d

# Run all unit tests
dotnet test tests/RequestGuardKit.Core.Tests
dotnet test tests/RequestGuardKit.AspNetCore.Tests

# Run integration tests (requires Docker)
dotnet test tests/RequestGuardKit.IntegrationTests

# Run the sample API
dotnet run --project samples/RequestGuardKit.SampleApi
# → http://localhost:5275/swagger
```

---

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md).

---

## License

MIT — see [LICENSE](LICENSE).
