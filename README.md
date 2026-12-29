# EtlTelemetryService

[![CI](https://github.com/dskryzhevskyi/etl-telemetry-service/actions/workflows/ci.yml/badge.svg)](https://github.com/dskryzhevskyi/etl-telemetry-service/actions/workflows/ci.yml)
[![Daily Checks](https://github.com/dskryzhevskyi/etl-telemetry-service/actions/workflows/daily.yml/badge.svg)](https://github.com/dskryzhevskyi/etl-telemetry-service/actions/workflows/daily.yml)
![.NET 11](https://img.shields.io/badge/.NET-11.0-512BD4?logo=dotnet&logoColor=white)
![PostgreSQL 19](https://img.shields.io/badge/PostgreSQL-19-4169E1?logo=postgresql&logoColor=white)
![OpenTelemetry](https://img.shields.io/badge/OpenTelemetry-OTLP-F5A800?logo=opentelemetry&logoColor=white)
![License: MIT](https://img.shields.io/badge/License-MIT-0F766E.svg)

A lightweight telemetry service for tracking **ETL pipeline runs, execution stages, retries, and quarantined records** built with **.NET 11**, **ASP.NET Core Minimal API**, **Dapper**, **PostgreSQL 19**, and **OpenTelemetry**.

> **Status:** Working PoC / reference implementation focused on core ETL telemetry, batch error quarantine, and CI/CD & deployment patterns.

---

## Key Features

- **Full ETL Lifecycle Tracking:** Record pipeline runs (`succeeded`, `partial`, `failed`), ordered stages with retry counts, and row-level metrics (`rows_read`, `rows_written`, `rows_quarantined`).
- **Error Quarantine & Batching:** Isolate malformed records without aborting the entire pipeline, with `BufferedErrorTracker` for batch writes and `PayloadTruncator` to cap oversized JSON payloads.
- **OpenTelemetry Observability:** Built-in tracing and metrics for ASP.NET Core, `HttpClient`, `Npgsql`, and custom `EtlTelemetry` spans/counters with conditional OTLP export (`OTEL_EXPORTER_OTLP_ENDPOINT`) and low-cardinality metric tags.
- **Configurable JWT Security:** Optional JWT Bearer authentication (`Auth:Enabled`) protecting all `/api/*` endpoints while keeping `/health` anonymous for orchestrators.
- **Error Handling & Timeouts:** Consistent RFC 7807 `ProblemDetails` responses mapping PostgreSQL error states (`23505` -> `409`, `23503` -> `404`, `22P02` -> `400`) and configurable request timeouts.
- **Three-Tier Test Pyramid:** Unit tests, PostgreSQL integration tests, and Docker Compose HTTP smoke tests wired into GitHub Actions CI.

---

## Documentation

- [Architecture Overview](docs/architecture_overview.md) — layer responsibilities, Dapper + `NpgsqlDataSource`, computed durations, and OpenTelemetry tagging.
- [Performance and Memory](docs/performance_and_memory.md) — binary `COPY` batching, bounded channel backpressure, memory ceiling caveats, and UTF-8 byte-safe payload truncation.
- [Reliability and Delivery](docs/reliability_and_delivery.md) — error delivery semantics, graceful shutdown draining, timeouts, `/health`, and HTTP error mapping.
- [ADR 001: Dapper and Binary COPY](docs/decisions/adr_001_dapper_and_binary_copy.md) — rationale and trade-offs for explicit SQL and binary `COPY`.
- [ADR 002: Bounded Buffering and Delivery](docs/decisions/adr_002_bounded_buffering_and_delivery.md) — rationale and trade-offs for bounded channel buffering and best-effort background flushes.
- [ADR 003: Observability and Error Mapping](docs/decisions/adr_003_observability_and_error_mapping.md) — low-cardinality telemetry tags, `/health` behavior, and `ProblemDetails` status mapping.

---

## Architecture

```mermaid
flowchart TD
    Worker["ETL Workers / Clients"] -->|HTTP JSON| Api["EtlTracker.Api<br/>Minimal API · JWT<br/>Timeouts · ProblemDetails"]
    Api --> Infra["EtlTracker.Infrastructure<br/>Dapper · BufferedErrorTracker<br/>PayloadTruncator"]
    Infra -->|Npgsql| Db[("PostgreSQL 19<br/>runs · stages · errors")]
    Api -.->|OTLP Traces & Metrics| Otel["OpenTelemetry Collector<br/>Jaeger / Grafana / Aspire"]
```

---

## Run Lifecycle

```mermaid
sequenceDiagram
    participant W as ETL Worker
    participant A as EtlTracker.Api
    participant DB as PostgreSQL 19

    W->>A: POST /api/runs (StartEtlRunCommand)
    A->>DB: INSERT etl_runs
    A-->>W: 201 Created (runId)

    W->>A: POST /api/runs/{runId}/stages
    A->>DB: INSERT etl_run_stages
    A-->>W: 201 Created (stageId)

    W->>A: POST /api/runs/{runId}/errors/batch
    A->>DB: Batch INSERT etl_run_errors (quarantine)
    A-->>W: 202 Accepted

    W->>A: POST /api/stages/{stageId}/complete
    A->>DB: UPDATE etl_run_stages
    A-->>W: 204 No Content

    W->>A: POST /api/runs/{runId}/complete
    A->>DB: UPDATE etl_runs (succeeded / partial / failed)
    A-->>W: 204 No Content
```

---

## Data Model

```mermaid
classDiagram
    class etl_runs {
        +uuid run_id PK
        +text pipeline_name
        +text source_system
        +text environment
        +text status
        +timestamptz started_at
        +timestamptz finished_at
        +bigint rows_read
        +bigint rows_written
        +bigint rows_quarantined
        +text trace_id
    }

    class etl_run_stages {
        +uuid stage_id PK
        +uuid run_id FK
        +text stage_name
        +int stage_order
        +int attempt
        +int retry_count
        +text status
        +bigint rows_in
        +bigint rows_out
    }

    class etl_run_errors {
        +bigint error_id PK
        +uuid run_id FK
        +uuid stage_id FK
        +text error_code
        +text severity
        +bool quarantine
        +bool truncated
        +jsonb payload
    }

    etl_runs "1" --> "0..*" etl_run_stages : has stages
    etl_runs "1" --> "0..*" etl_run_errors : records errors
    etl_run_stages "0..1" --> "0..*" etl_run_errors : optional stage
```

---

## Project Structure

```text
.
├── .github/workflows/             # CI (ci.yml), scheduled checks (daily.yml), and CD (deploy.yml)
├── docs/                          # Architecture, performance, reliability notes, and ADRs
├── infra/                         # Azure Container Apps IaC (main.bicep, main.dev/prod.bicepparam)
├── postman/                       # Postman collection (etl-telemetry.postman_collection.json)
├── sql/                           # PostgreSQL schema (001_schema.sql, 002_comments.sql)
├── src/
│   ├── EtlTracker.Core/           # Domain models, commands, abstractions, OpenTelemetry meters/sources
│   ├── EtlTracker.Infrastructure/ # Dapper repositories, BufferedErrorTracker, PayloadTruncator
│   ├── EtlTracker.Api/            # ASP.NET Core Minimal API host and EtlTracker.Api.http
│   └── EtlTracker.SampleWorker/   # Example worker demonstrating direct library usage
├── tests/
│   └── EtlTracker.Tests/          # Unit tests
├── integration/
│   └── EtlTracker.IntegrationTests/ # Repository & buffering tests against PostgreSQL
├── smoke/
│   └── EtlTracker.SmokeTests/     # End-to-end HTTP smoke tests against Docker Compose
├── Dockerfile
├── docker-compose.yml
├── docker-compose.onprem.yml
├── .env.example
└── LICENSE
```

---

## HTTP API Endpoints

| Method | Endpoint | Description |
| :--- | :--- | :--- |
| `GET` | `/health` | Database connectivity check via `SELECT 1` (always anonymous, 2s timeout) |
| `POST` | `/api/runs` | Start a new ETL run and bind/generate `TraceId` |
| `GET` | `/api/runs/{runId}` | Retrieve run details (`404` if not found) |
| `POST` | `/api/runs/{runId}/complete` | Complete a run, record final status and duration |
| `POST` | `/api/runs/{runId}/stages` | Start a pipeline stage with order and attempt number |
| `GET` | `/api/runs/{runId}/stages` | List all stages for a run |
| `POST` | `/api/stages/{stageId}/complete` | Complete a stage with row counters and retry count |
| `POST` | `/api/runs/{runId}/errors` | Record a single system or quarantine error |
| `POST` | `/api/runs/{runId}/errors/batch` | Batch-insert errors and quarantined records (max 1,000 per request) |
| `GET` | `/api/runs/{runId}/errors?quarantineOnly=true` | List errors for a run with optional quarantine filter |

> In `Development`, OpenAPI schema is exposed at `/openapi/v1.json`. Ready-to-use end-to-end requests are available in `src/EtlTracker.Api/EtlTracker.Api.http` and `postman/etl-telemetry.postman_collection.json`.

---

## Quick Start (Docker Compose)

1. **Create a local `.env` file** from the template:
   ```bash
   cp .env.example .env
   ```

2. **Start PostgreSQL and `EtlTracker.Api`:**
   ```bash
   docker compose up -d --build --wait
   ```

3. **Verify the service is healthy:**
   ```bash
   curl http://localhost:5012/health
   ```
   Expected response:
   ```json
   {
     "status": "Healthy",
     "database": "Reachable"
   }
   ```

4. **Stop and clean up:**
   ```bash
   docker compose down -v --remove-orphans
   ```

---

## On-Premises Deployment (Docker Secrets)

For customer-hosted or production-like environments where database credentials must not appear in container environment variables (`docker inspect`), use `docker-compose.onprem.yml`. It pulls a versioned image from GHCR and mounts the PostgreSQL password as a Docker secret (`/run/secrets`), which PostgreSQL reads via `POSTGRES_PASSWORD_FILE` and `EtlTracker.Api` loads via `AddKeyPerFile("/run/secrets", optional: true)`.

1. **Create a `.env` file** with non-secret settings (`POSTGRES_DB`, `POSTGRES_USER`, `API_PORT`, and `APP_VERSION`):
   ```bash
   cp .env.example .env
   ```

2. **Create the secret file** without a trailing newline or UTF-8 BOM:
   * **Linux / macOS:**
     ```bash
     mkdir -p secrets
     openssl rand -base64 24 | tr -d '\n' > secrets/postgres_password.txt
     ```
   * **Windows (PowerShell):**
     ```powershell
     New-Item -ItemType Directory -Force -Path .\secrets | Out-Null
     $pass = [Convert]::ToBase64String([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
     [System.IO.File]::WriteAllText((Join-Path (Get-Location) "secrets\postgres_password.txt"), $pass, [System.Text.UTF8Encoding]::new($false))
     ```
   > **Linux permissions note:** `EtlTracker.Api` runs as the non-root `app` user (UID `1654`). Ensure `secrets/postgres_password.txt` is readable by UID `1654` (for example, `chown 1654:1654 secrets/postgres_password.txt && chmod 400 secrets/postgres_password.txt` on a production host).

3. **Start the stack** with a pinned image tag (required; set `APP_VERSION` inline or in `.env`):
   ```bash
   APP_VERSION=sha-<commit> docker compose -f docker-compose.onprem.yml up -d --wait
   ```

4. **Verify health and confirm no password is exposed in environment variables:**
   ```bash
   curl http://localhost:5012/health
   docker inspect etl-telemetry-api --format '{{json .Config.Env}}'
   ```

5. **Stop the stack** (add `-v` only if you want to delete the `pgdata` volume):
   ```bash
   docker compose -f docker-compose.onprem.yml down
   ```

---

## Configuration

All settings can be configured via `appsettings.json` or environment variables (see `.env.example`):

| Variable | Default | Description |
| :--- | :--- | :--- |
| `ConnectionStrings__TelemetryDb` | *(required)* | PostgreSQL connection string |
| `RequestTimeouts__DefaultSeconds` | `10` | Default HTTP request timeout |
| `RequestTimeouts__HealthSeconds` | `2` | `/health` endpoint timeout |
| `HttpsRedirection__Enabled` | `false` | Enables HTTPS redirection middleware |
| `Auth__Enabled` | `false` | Enables JWT Bearer authentication for `/api/*` |
| `Auth__Authority` | `""` | OIDC/JWT issuer authority (required when `Auth__Enabled=true`) |
| `Auth__Audience` | `""` | Expected JWT audience (required when `Auth__Enabled=true`) |
| `Auth__RequireHttpsMetadata` | `true` | Require HTTPS for OIDC discovery metadata |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | *(unset)* | Enables OTLP trace & metric export when set (e.g. `http://localhost:4317`) |

---

## Running Tests

### Unit Tests
```bash
dotnet test tests/EtlTracker.Tests/EtlTracker.Tests.csproj
```

### Integration Tests (requires running PostgreSQL)
```bash
export ETL_TEST_CONNECTION_STRING="Host=localhost;Port=5433;Database=etl_telemetry_smoke;Username=smoke_user;Password=smoke_password"
dotnet test integration/EtlTracker.IntegrationTests/EtlTracker.IntegrationTests.csproj
```

### Smoke Tests (against Docker Compose)
```bash
docker compose up -d --build --wait
export SMOKE_BASE_URL="http://localhost:5012/"
dotnet test smoke/EtlTracker.SmokeTests/EtlTracker.SmokeTests.csproj
docker compose down -v --remove-orphans
```

---

## Deployment & Infrastructure as Code (Azure Container Apps)

### Infrastructure Provisioning (Bicep)

The `infra/` directory defines the Azure infrastructure declaratively using Bicep:

- **`infra/main.bicep`** — provisions a Log Analytics Workspace, an Azure Container Apps Managed Environment, and the `etl-telemetry-api` Container App (HTTPS ingress on port `8080`, `/health` readiness and liveness probes, Container App secret reference for `ConnectionStrings__TelemetryDb`, optional OTLP/JWT configuration, and HTTP concurrency autoscaling).
- **`infra/main.dev.bicepparam` / `infra/main.prod.bicepparam`** — environment-specific parameter files reading secrets and immutable image references from environment variables (`CONTAINER_IMAGE`, `TELEMETRY_DB_CONNECTION_STRING`, and `AUTH_AUTHORITY` / `AUTH_AUDIENCE` in `prod`).

Validate locally with Bicep CLI:
```bash
bicep lint infra/main.bicep
bicep build infra/main.bicep --stdout > /dev/null
```

Provision or update a resource group:
```bash
az deployment group create \
  --resource-group <resource-group> \
  --template-file infra/main.bicep \
  --parameters infra/main.dev.bicepparam
```

### Staged CD Workflow

A manual workflow in `.github/workflows/deploy.yml` (`workflow_dispatch`) demonstrates staged promotion (`dev` -> `test` -> `prod`) to Azure Container Apps using GitHub OIDC authentication (`id-token: write`) and an immutable image digest (`@sha256:...`) pushed to GHCR:

- **GitHub Environments (`dev`, `test`, `prod`):** each stage is scoped to its own environment (allowing approval gates on `prod` and explicit `deploy_prod` opt-in).
- **OIDC Authentication:** uses `azure/login@v3` with `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, and `AZURE_SUBSCRIPTION_ID` secrets (no long-lived service principal keys or passwords) plus `AZURE_RESOURCE_GROUP` and `AZURE_CONTAINER_APP_NAME` environment variables.
- **Health Verification:** polls `/health` after each container update before moving to the next stage.

---

## License

This project is licensed under the [MIT License](LICENSE).