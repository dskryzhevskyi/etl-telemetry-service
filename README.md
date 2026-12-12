# ETL Telemetry Service

ETL execution telemetry and data-quarantine tracking service/library on **.NET 11**, **Dapper**, **Npgsql**, and **PostgreSQL** (`etl_telemetry` schema), with binary `COPY` batching, buffered error ingestion, and HTTP API endpoints.

## Repository Structure

```text
├── src/
│   ├── EtlTracker.Core/             # Domain models, status/severity constants, contracts, and telemetry primitives
│   ├── EtlTracker.Infrastructure/   # PostgreSQL repositories (Dapper + Npgsql), SQL schema, buffering, and truncation
│   └── EtlTracker.Api/              # ASP.NET Core Web API host, endpoints, and observability wiring
├── sql/
│   ├── 001_schema.sql               # PostgreSQL schema and tables in `etl_telemetry`
│   └── 002_comments.sql             # Database catalog comments
├── tests/
│   └── EtlTracker.Tests/            # Unit tests (xUnit)
├── integration/
│   └── EtlTracker.IntegrationTests/ # Integration tests against PostgreSQL & hosted background services
├── smoke/
│   └── EtlTracker.SmokeTests/       # End-to-end smoke tests against running API + PostgreSQL stack
├── docker-compose.yml               # Local/CI stack (PostgreSQL 17 + EtlTracker.Api)
└── .github/workflows/               # CI workflows (including daily integration and smoke checks)
```

## Architecture & Key Components

* **`src/EtlTracker.Core`** — domain constants (`EtlRunStatus`, `EtlStageStatus`, `EtlErrorSeverity`), models (`EtlRun`, `EtlRunStage`, `EtlRunError`), commands (`StartEtlRunCommand`, `CompleteEtlRunCommand`, `StartEtlStageCommand`, `CompleteEtlStageCommand`, `RecordEtlErrorCommand`), and repository interfaces (`IEtlRunRepository`, `IEtlStageRepository`, `IEtlErrorRepository`).
* **`src/EtlTracker.Infrastructure`** — Dapper + Npgsql repository implementations backed by `NpgsqlDataSource`, `PayloadTruncator` for safe UTF-8 byte-budget truncation into `jsonb`, binary `COPY` (`BeginBinaryImportAsync`) in `AddErrorsBatchAsync`, and `BufferedErrorTracker` (`Channel<T>` + `BackgroundService` + `PeriodicTimer`) with batching, periodic flushing, and shutdown draining.
* **`src/EtlTracker.Api`** — ASP.NET Core Web API exposing run, stage, and error telemetry endpoints.
* **`sql/`** — schema initialization (`001_schema.sql`) and comments (`002_comments.sql`) applied automatically on first PostgreSQL container startup via `/docker-entrypoint-initdb.d`.

## PostgreSQL Schema (`etl_telemetry`)

* **`etl_runs`** — pipeline runs (`run_id`, `pipeline_name`, `source_system`, `tool_name`, `tool_version`, `environment`, `status`, `started_at`, `finished_at`, generated `duration_ms`, `rows_read`, `rows_written`, `rows_quarantined`, `trace_id`, `metadata`, `created_at`).
* **`etl_run_stages`** — stage attempts per run (`stage_id`, `run_id`, `stage_name`, `stage_order`, `attempt`, `retry_count`, `status`, `started_at`, `finished_at`, generated `duration_ms`, `rows_in`, `rows_out`, `rows_failed`, `rows_skipped`, `metrics`, `created_at`), unique on `(run_id, stage_name, attempt)`.
* **`etl_run_errors`** — runtime errors and quarantined source records (`error_id`, `run_id`, `stage_id`, `occurred_at`, `severity`, `quarantine`, `truncated`, `error_code`, `error_message`, `record_key`, `payload`, `context`).

## Local Setup & Running Tests

### 1. Start PostgreSQL & API via Docker Compose

```bash
export POSTGRES_DB=etl_telemetry_smoke
export POSTGRES_USER=smoke_user
export POSTGRES_PASSWORD=smoke_password
export POSTGRES_PORT=55432
export API_PORT=5012
export SMOKE_BASE_URL=http://localhost:5012/

docker compose up -d --build --wait
```

### 2. Run Test Suites

```bash
# Unit tests
dotnet test tests/EtlTracker.Tests/EtlTracker.Tests.csproj

# Integration tests (requires PostgreSQL initialized with sql/001_schema.sql)
export ETL_TEST_CONNECTION_STRING="Host=localhost;Port=55432;Database=etl_telemetry_smoke;Username=smoke_user;Password=smoke_password"
dotnet test integration/EtlTracker.IntegrationTests/EtlTracker.IntegrationTests.csproj

# Smoke tests (requires running API)
dotnet test smoke/EtlTracker.SmokeTests/EtlTracker.SmokeTests.csproj
```

### 3. Tear Down Environment

```bash
docker compose down -v --remove-orphans
```