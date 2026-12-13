# Architecture Overview

`EtlTelemetryService` is structured as a layered .NET 11 and PostgreSQL 19 telemetry service focused on tracking ETL pipeline runs, ordered stage attempts, retries, and quarantined records without blocking data ingestion pipelines.

---

## Layer Responsibilities

- **`EtlTracker.Core`**: Domain status/severity constants (`EtlRunStatus`, `EtlStageStatus`, `EtlErrorSeverity`), command contracts (`StartEtlRunCommand`, `CompleteEtlRunCommand`, `StartEtlStageCommand`, `CompleteEtlStageCommand`, `RecordEtlErrorCommand`), read models (`EtlRun`, `EtlRunStage`, `EtlRunError`), repository interfaces, and OpenTelemetry primitives (`EtlTelemetry`). Has no dependency on PostgreSQL or HTTP.
- **`EtlTracker.Infrastructure`**: PostgreSQL persistence via Dapper and `NpgsqlDataSource`, binary `COPY` batch inserts for error/quarantine records, `PayloadTruncator` for UTF-8 byte-safe payload trimming, and `BufferedErrorTracker` (`BackgroundService` backed by a bounded channel).
- **`EtlTracker.Api`**: ASP.NET Core Minimal API host exposing `/health` and `/api/*` endpoints, request timeouts, optional JWT Bearer authentication (`Auth:Enabled`), RFC 7807 `ProblemDetails` exception mapping, and OpenTelemetry tracing/metrics instrumentation.
- **`EtlTracker.SampleWorker`**: Reference console worker demonstrating direct repository usage across multi-stage execution, retries, quarantine batching, and run finalization.

---

## Key Design Choices

### Dapper + `NpgsqlDataSource` Instead of an ORM
Telemetry workloads favor predictable SQL execution over change tracking or dynamic LINQ translation:
- Explicit SQL gives direct control over PostgreSQL-specific constructs such as `jsonb` casting (`@MetadataJson::jsonb`), `COALESCE` updates that preserve existing JSONB when optional metadata is omitted, and binary `COPY FROM STDIN (FORMAT BINARY)` for error batches.
- `NpgsqlDataSource` provides thread-safe connection pooling and integrates cleanly with `Npgsql` OpenTelemetry tracing.

### Computed Durations in PostgreSQL
Both `etl_runs.duration_ms` and `etl_run_stages.duration_ms` are defined as `GENERATED ALWAYS AS (...) STORED` columns from `started_at` and `finished_at`:
- Duration stays consistent with database timestamps and cannot drift out of sync across clients or retries.
- `NULL` is naturally preserved while a run or stage is still in `running` state.

### Observability Separation
`EtlTelemetry` defines a single `ActivitySource` and `Meter` (`EtlTracker.Core`) with low-cardinality tags (`etl.pipeline_name`, `etl.stage_name`, `etl.status`, `etl.severity`, `etl.quarantine`, `etl.truncated`, `deployment.environment`). High-cardinality identifiers (`run_id`, `stage_id`, `record_key`) stay in the database and trace spans rather than metric tag sets.