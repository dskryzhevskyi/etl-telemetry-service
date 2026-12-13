# ADR 003: Low-Cardinality Telemetry and Centralized HTTP Error Mapping

- **Status:** Accepted
- **Context:** As a telemetry service called during ETL execution, `EtlTelemetryService` needs observability that does not blow up metric series cardinality and predictable HTTP responses for callers and orchestrators.
- **Decision:** Define a dedicated `ActivitySource` and `Meter` (`EtlTelemetry`) with low-cardinality tags (pipeline/stage names, statuses, severity, quarantine/truncated flags, deployment environment), keep `OTEL_EXPORTER_OTLP_ENDPOINT` export conditional, keep `/health` anonymous with a dedicated timeout, and map PostgreSQL error states (`23505`, `23503`, `22P02`) and validation errors to `ProblemDetails` responses.
- **Consequences:**
  - *Pros:* Prevents high-cardinality label explosion (`run_id`, `stage_id`, `record_key`) in metrics backends, keeps `/health` accessible to orchestrators even when `Auth:Enabled=true`, and gives API clients consistent RFC 7807 error payloads.
  - *Cons:* High-cardinality identifiers must be queried in PostgreSQL or inspected on individual trace spans rather than aggregated directly via metric tags, and any new PostgreSQL constraint code that needs custom HTTP status handling must be added to the central exception mapping.
- **When to Revisit:** If observability requirements demand per-run or per-tenant metric aggregation, or if additional domain error codes require distinct HTTP status mappings.