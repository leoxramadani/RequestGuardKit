# RequestGuardKit – Architecture

## Project layout

```
RequestGuardKit/
├── src/
│   ├── RequestGuardKit.Core/           ← Zero external deps; interfaces & models
│   ├── RequestGuardKit.AspNetCore/     ← Middleware + IdempotencyExecutor + [Idempotent] metadata + DI wiring
│   ├── RequestGuardKit.Redis/          ← StackExchange.Redis storage provider
│   └── RequestGuardKit.SqlServer/      ← Microsoft.Data.SqlClient + Dapper provider
├── tests/
│   ├── RequestGuardKit.Core.Tests/     ← Pure unit tests (no I/O)
│   ├── RequestGuardKit.AspNetCore.Tests/ ← TestServer-based middleware tests
│   └── RequestGuardKit.IntegrationTests/ ← Testcontainers (Redis + SQL Server)
├── samples/
│   └── RequestGuardKit.SampleApi/      ← Runnable minimal-API demo
└── docs/
    ├── architecture.md
    ├── failure-scenarios.md
    ├── release-notes.md
    └── sql/
        └── create_idempotency_table.md
```

## Dependency rules

| Project | Allowed dependencies |
|---|---|
| Core | None (pure .NET BCL) |
| AspNetCore | Core, Microsoft.AspNetCore.App |
| Redis | Core, StackExchange.Redis |
| SqlServer | Core, Microsoft.Data.SqlClient, Dapper |
| Tests | Appropriate src project + xUnit + FluentAssertions |
| SampleApi | AspNetCore, Core, SqlServer |

## Request lifecycle (state machine)

```
                    ┌──────────────────────────────────┐
                    │  Incoming POST/PUT/PATCH request  │
                    └───────────────┬──────────────────┘
                                    │
                      Header present? (Idempotency-Key)
                       ┌────────────┴──────────────┐
                      No                           Yes
                       │                            │
                  Pass-through            Compute fingerprint
                                                    │
                                        TryAcquire(key, fp)
                             ┌──────────┬───────────┴──────────┬────────────────┐
                        Acquired    Completed             Conflict         FpMismatch
                             │           │                    │                 │
                    Execute handler  Replay 200/201   Wait-and-retry        Return 422
                             │                          or Return 409
                   ┌─────────┴──────────┐
                Success               Failure
                   │                    │
              Store response         Release key
              (Complete)             (client may retry)
```

## Atomicity

### Redis
`SET key value NX EX ttl` is a single atomic O(1) command.  
Exactly one concurrent caller receives a successful SET; all others see the existing value.

### SQL Server
`INSERT` against a `UNIQUE` constraint is atomic at the database level.  
Only one INSERT can succeed for a given key; subsequent callers see a `2627` exception and fall into the read path.

## Lock token (compare-and-swap)

Each acquired record carries a randomly generated `LockToken`.  
`CompleteAsync` and `ReleaseAsync` only act on records where the stored `LockToken` matches,  
preventing a stale or crashed owner from modifying another owner's record.
