# Reliability and Delivery

This document describes how `EtlTelemetryService` handles shutdown draining, transient failures, and HTTP error translation.

---

## Error Delivery Guarantees

### Direct Repository Calls (`IEtlErrorRepository`)
- `AddErrorAsync` and `AddErrorsBatchAsync` execute directly against PostgreSQL and propagate exceptions to the caller if the connection or query fails.
- Binary `COPY` is atomic per batch: if an error occurs mid-batch, the batch is not committed.

### Buffered Tracker (`IBufferedErrorTracker` / `BufferedErrorTracker`)
- **Graceful Shutdown**: On host stop, the writer is completed and `DrainRemainingAsync` attempts to flush queued and locally buffered items within `ShutdownDrainTimeout`. If the timeout expires, remaining pending items are logged as a warning.
- **Database Outages**: If `FlushBatchAsync` encounters a non-cancellation exception while writing to `IEtlErrorRepository`, it logs the error and clears the current batch so a stalled database does not spin forever on a stuck batch. Delivery semantics for buffered background flushes are therefore **best-effort** rather than guaranteed at-least-once persistence.

---

## Timeouts and Health Checks

- **Request Timeouts**: Configured via `RequestTimeouts:DefaultSeconds` (default `10s`, returning `504 Gateway Timeout`) and `RequestTimeouts:HealthSeconds` (default `2s` on `/health`).
- **Health Endpoint (`/health`)**: Always anonymous (even when `Auth:Enabled=true`) so container orchestrators and load balancers can probe readiness without tokens.

---

## HTTP Error Mapping

`Program.cs` centralizes exception handling with `ProblemDetails`:
- PostgreSQL `23505` (`UniqueViolation`) -> `409 Conflict`
- PostgreSQL `23503` (`ForeignKeyViolation`) -> `404 Not Found`
- PostgreSQL `22P02` (`InvalidTextRepresentation`) -> `400 Bad Request`
- `ArgumentException` -> `400 Bad Request`
- Unhandled exceptions -> `500 Internal Server Error`