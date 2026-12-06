# RequestGuardKit – Failure Scenarios

This document describes how RequestGuardKit behaves in each realistic failure mode.

---

## 1. API crashes after creating the order but before CompleteAsync

**Scenario**
1. Client sends POST with Idempotency-Key `K`.
2. Server acquires key `K` → state: **Processing**.
3. Server creates order #1001 in SQL.
4. Server crashes — `CompleteAsync` is never called.

**What happens**
- The key `K` remains in **Processing** state in Redis (until TTL) or SQL.
- The client retries → hits the **Conflict** path.

**Mitigation options documented**
- **Redis TTL**: the key expires after `DefaultExpiration` (default 24 h). Client can retry after expiry. Duplicate order risk.
- **WaitAndRetry**: caller waits up to `ConflictMaxRetries × ConflictRetryDelay`. If the original lock holder is dead, it will time out and the caller eventually gets a 409.
- **Recommended**: Wrap the business operation in a database transaction. Use a unique constraint on the order's client-supplied reference to prevent true duplicates even if the idempotency key is replayed.

> **Limitation documented in README**: This library cannot guarantee exactly-once execution when the application crashes between business operation completion and `CompleteAsync`. Design your business operations to be idempotent at the SQL layer too (e.g., `INSERT ... WHERE NOT EXISTS`).

---

## 2. Redis goes down during execution

**Scenario**
- Redis becomes unreachable after the key is acquired.

**What happens**
- `CompleteAsync` or `ReleaseAsync` will throw a `RedisConnectionException`.
- The key remains in **Processing** state until TTL expires.
- Subsequent requests with the same key return 409 until TTL expires.

**Recommendation**: Use Redis Sentinel or Redis Cluster for high availability. Consider the SQL Server provider for stronger durability requirements.

---

## 3. Two requests arrive simultaneously (race condition)

**Scenario**
- Two identical requests hit two different server instances at the same millisecond.

**What happens (Redis)**
- Both issue `SET NX`. Redis serialises these; exactly one succeeds.
- Winner → **Acquired**, executes normally.
- Loser → reads existing record → **Conflict** or (after a poll) **Completed**.

**What happens (SQL Server)**
- Both issue `INSERT`. The database serialises via the unique index.
- Winner → INSERT succeeds → **Acquired**.
- Loser → `SqlException 2627` → reads existing record → **Conflict**.

---

## 4. Same key, different payload (fingerprint mismatch)

**Scenario**
- Client sends POST with key `K` and body `{"amount": 100}`.
- Later sends POST with key `K` and body `{"amount": 999}`.

**What happens**
- Second request returns HTTP **422 Unprocessable Entity**.
- Body: `{ "error": "idempotency_key_reused", "message": "..." }`.

---

## 5. Client disconnects during processing

**Scenario**
- Client times out and disconnects.
- `context.RequestAborted` fires.

**What happens**
- `TryAcquireAsync` and other `await`ed calls receive `OperationCanceledException`.
- The middleware catches unhandled exceptions and calls `ReleaseAsync` so the key is freed.

---

## 6. Response is too large to buffer

**What happens**
- The middleware buffers the response in a `MemoryStream` before writing it to the client.
- Very large responses (e.g., file downloads) will consume proportional memory.

**Recommendation**: Only apply idempotency middleware/filter to endpoints with bounded response sizes (e.g., JSON APIs). Do not apply it to streaming or file-download endpoints.
