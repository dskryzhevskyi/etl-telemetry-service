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