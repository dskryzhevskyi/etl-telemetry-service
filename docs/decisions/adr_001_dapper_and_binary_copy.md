# ADR 001: Use Dapper and PostgreSQL Binary COPY Instead of an ORM

- **Status:** Accepted
- **Context:** `EtlTelemetryService` records pipeline runs, stage attempts, and batches of error/quarantine rows into PostgreSQL 19. Error batches can contain many malformed records produced during a single stage or run.
- **Decision:** Use Dapper over `NpgsqlDataSource` for standard queries and updates, and use `NpgsqlDataSource.BeginBinaryImportAsync` (`COPY ... FROM STDIN (FORMAT BINARY)`) for `IEtlErrorRepository.AddErrorsBatchAsync`.
- **Consequences:**
  - *Pros:* Explicit control over PostgreSQL `jsonb` casts, `COALESCE` updates that preserve existing JSONB when optional metadata is omitted, and fast binary batch ingestion without per-row parameterized command overhead.
  - *Cons:* SQL statements and column mappings are maintained by hand rather than generated or tracked by an ORM, requiring disciplined integration tests against PostgreSQL.
- **When to Revisit:** If domain complexity or schema evolution outgrows hand-written SQL and simple schema scripts, or if a dedicated migration runner is introduced alongside the repository.