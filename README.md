# etl-telemetry-service-dev

Private working repository for developing and testing **etl-telemetry-service** (ETL run/stage tracking, error quarantine, OpenTelemetry metrics/traces, and integrations) before promoting clean slices to the public repository.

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
