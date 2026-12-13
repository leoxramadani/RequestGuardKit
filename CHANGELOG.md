# Changelog

All notable changes to RequestGuardKit are documented in this file.
The format follows [Keep a Changelog](https://keepachangelog.com/en/1.0.0/).
This project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]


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
