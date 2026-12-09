# Contributing to RequestGuardKit

Thank you for your interest in contributing!

## Reporting bugs

Open a [GitHub Issue](https://github.com/leoxramadani/RequestGuardKit/issues) and include:
- .NET version and OS
- Minimal reproduction code
- Expected vs actual behavior

## Submitting pull requests

1. Fork the repository and create a feature branch from `develop`.
2. Run all tests locally before submitting:
   ```bash
   dotnet test
   ```
3. For integration tests that require Docker, use `docker compose up -d` first.
4. Add or update tests for any changed behavior.
5. Update `CHANGELOG.md` under the `[Unreleased]` section.
6. Open a PR against `develop`, not `main`.

## Code style

- C# 13 / .NET 10 idioms
- Nullable reference types enabled everywhere
- XML doc comments on all public APIs
- No magic numbers — use named constants or option properties

## Running tests

```bash
# Unit tests only (no Docker needed)
dotnet test tests/RequestGuardKit.Core.Tests
dotnet test tests/RequestGuardKit.AspNetCore.Tests

# Integration tests (requires Docker Desktop)
docker compose up -d
dotnet test tests/RequestGuardKit.IntegrationTests
```

## Questions

Open a [GitHub Discussion](https://github.com/leoxramadani/RequestGuardKit/discussions).
