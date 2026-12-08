# etl-telemetry-service-dev

Private working repository for developing and testing **etl-telemetry-service** (ETL run/stage tracking, error quarantine, OpenTelemetry metrics/traces, and integrations) before promoting clean slices to the public repository.

## Repository Structure (.NET 11)

```text
etl-telemetry-service-dev/
├── EtlTelemetryService.sln          # .NET 11 solution file
├── .gitignore                       # Ignores build artifacts (bin/, obj/), local secrets, and IDE files
├── README.md                        # Workspace overview, structure, and local setup notes
├── src/
│   ├── EtlTracker.Core/             # Domain models, contracts, and EtlTelemetry (Meter + ActivitySource)
│   ├── EtlTracker.Infrastructure/   # PostgreSQL data access (Dapper + Npgsql), SQL schema, and buffered persistence
│   └── EtlTracker.Api/              # ASP.NET Core Web API host, endpoints, auth config, and OpenTelemetry wiring
└── tests/
    └── EtlTracker.Tests/            # xUnit test suite referencing Core and Infrastructure
```

### Projects & Folders
- **`src/EtlTracker.Core`** — независимое от БД и веб-хоста ядро: сущности/модели прогонов, стадий и ошибок, контракты и `EtlTelemetry` (`Meter` + `ActivitySource`).
- **`src/EtlTracker.Infrastructure`** — персистентность в PostgreSQL через `Dapper` и `Npgsql`, SQL-скрипты схемы (`etl_runs`, `etl_run_stages`, `etl_run_errors`) и буферизованная запись событий.
- **`src/EtlTracker.Api`** — точка входа ASP.NET Core (.NET 11): HTTP-эндпоинты, настройки безопасности и подключение OpenTelemetry.
- **`tests/EtlTracker.Tests`** — тесты на xUnit с подключением `EtlTracker.Core` и `EtlTracker.Infrastructure`.
- **Корневые файлы** — `EtlTelemetryService.sln` для сборки решения, `.gitignore` для игнорирования артефактов сборки и `README.md`; позже здесь появятся `docker-compose.yml` и `.env.example`.

## Current Focus
- Core schema & Dapper queries (`etl_runs`, `etl_run_stages`, `etl_run_errors`)
- Buffered telemetry/tracking ingestion and `EtlTelemetry` (`Meter` + `ActivitySource`)
- Local Docker Compose stack (PostgreSQL + observability/test fixtures)

## Local Setup
1. Copy `.env.example` / `appsettings.Development.json` (do not commit real secrets or local dumps).
2. Run `docker compose up -d`.
3. Start the service locally and run test scenarios/fixtures.

## Notes for Public Sync
- Keep experimental fixtures, rough drafts, and environment quirks isolated here.
- Promote only verified, self-contained parts with clean config and tests to `etl-telemetry-service`.

# ETL Telemetry Tracker (.NET + Dapper + Npgsql + PostgreSQL)

Lightweight ETL execution telemetry and data-quarantine tracking library for .NET batch pipelines, workers, and CLI utilities. Built around explicit contracts, Dapper/Npgsql persistence, binary `COPY` batching for high-volume error/quarantine writes, and a dedicated `etl_telemetry` PostgreSQL schema.

## Architecture

The solution separates domain contracts, PostgreSQL persistence, and sample execution:

* **`src/EtlTracker.Core`** — domain status/severity constants (`EtlRunStatus`, `EtlStageStatus`, `EtlErrorSeverity`), immutable `record` models (`EtlRun`, `EtlRunStage`, `EtlRunError`), write commands (`StartEtlRunCommand`, `CompleteEtlRunCommand`, `StartEtlStageCommand`, `CompleteEtlStageCommand`, `RecordEtlErrorCommand`), and repository interfaces (`IEtlRunRepository`, `IEtlStageRepository`, `IEtlErrorRepository`). Has no database or hosting dependencies.
* **`src/EtlTracker.Infrastructure`** — Dapper + Npgsql repository implementations (`EtlRunRepository`, `EtlRunStageRepository`, `EtlRunErrorRepository`) backed by `NpgsqlDataSource`, `PayloadTruncator` for UTF-8 byte-budget enforcement on JSONB payloads, binary `COPY` (`BeginBinaryImportAsync`) in `AddErrorsBatchAsync`, and DI registration via `AddEtlTrackerInfrastructure`.
* **`src/EtlTracker.SampleWorker`** — runnable console example showing a full run lifecycle with stage retries, quarantined records, and guaranteed run finalization.
* **`sql/`** — PostgreSQL schema (`001_schema.sql`) and database catalog comments (`002_comments.sql`).

## PostgreSQL Schema (`etl_telemetry`)

All telemetry objects live in the `etl_telemetry` schema:

* **`etl_runs`** — one row per pipeline run (`run_id`, `pipeline_name`, `source_system`, `tool_name`, `tool_version`, `environment`, `status`, `started_at`, `finished_at`, generated stored `duration_ms`, `rows_read`, `rows_written`, `rows_quarantined`, `trace_id`, `metadata`, `created_at`).
* **`etl_run_stages`** — stage attempts within a run (`stage_id`, `run_id`, `stage_name`, `stage_order`, `attempt`, `retry_count`, `status`, `started_at`, `finished_at`, generated stored `duration_ms`, `rows_in`, `rows_out`, `rows_failed`, `rows_skipped`, `metrics`, `created_at`), with uniqueness on `(run_id, stage_name, attempt)`.
* **`etl_run_errors`** — technical failures and quarantined source rows (`error_id`, `run_id`, `stage_id`, `occurred_at`, `severity`, `quarantine`, `truncated`, `error_code`, `error_message`, `record_key`, `payload`, `context`).

Apply scripts in order:

```bash
psql "$CONNECTION_STRING" -f sql/001_schema.sql
psql "$CONNECTION_STRING" -f sql/002_comments.sql
```