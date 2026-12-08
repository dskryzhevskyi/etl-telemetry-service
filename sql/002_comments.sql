SET search_path TO etl_telemetry, public;

-- Comments for etl_runs
COMMENT ON TABLE etl_runs IS 'ETL pipeline execution runs and aggregated run-level outcomes.';
COMMENT ON COLUMN etl_runs.run_id IS 'Unique run identifier (UUID), generated at execution start.';
COMMENT ON COLUMN etl_runs.pipeline_name IS 'Logical pipeline or business process name (e.g., catalog_import).';
COMMENT ON COLUMN etl_runs.source_system IS 'Data source identifier (vendor, catalog, API, ERP, etc.).';
COMMENT ON COLUMN etl_runs.tool_name IS 'Name of the executed CLI utility, worker, or service (e.g., KeystoneImport).';
COMMENT ON COLUMN etl_runs.tool_version IS 'Tool or build version used to track releases and regressions.';
COMMENT ON COLUMN etl_runs.environment IS 'Execution environment (dev, staging, prod).';
COMMENT ON COLUMN etl_runs.status IS 'Run status: running, succeeded, failed, or partial.';
COMMENT ON COLUMN etl_runs.started_at IS 'Actual run start timestamp (UTC).';
COMMENT ON COLUMN etl_runs.finished_at IS 'Run completion timestamp (UTC); NULL while the run is still in progress.';
COMMENT ON COLUMN etl_runs.duration_ms IS 'Run duration in milliseconds (computed as finished_at - started_at).';
COMMENT ON COLUMN etl_runs.rows_read IS 'Total number of records read/fetched from the source during the run.';
COMMENT ON COLUMN etl_runs.rows_written IS 'Total number of records successfully written/applied to the target store.';
COMMENT ON COLUMN etl_runs.rows_quarantined IS 'Total number of records routed to quarantine due to data or validation errors.';
COMMENT ON COLUMN etl_runs.trace_id IS 'Distributed tracing identifier (OpenTelemetry) linking the run to traces and logs.';
COMMENT ON COLUMN etl_runs.metadata IS 'Additional structured run metadata in JSONB format (launch parameters, files, batches).';
COMMENT ON COLUMN etl_runs.created_at IS 'Row insertion timestamp in the database (UTC).';

-- Comments for etl_run_stages
COMMENT ON TABLE etl_run_stages IS 'Execution stages within an ETL run, tracking attempts, retries, and row counts.';
COMMENT ON COLUMN etl_run_stages.stage_id IS 'Unique stage execution record identifier (UUID).';
COMMENT ON COLUMN etl_run_stages.run_id IS 'Foreign key referencing the parent run in etl_runs.';
COMMENT ON COLUMN etl_run_stages.stage_name IS 'Stage name (e.g., extract, parse, normalize, load).';
COMMENT ON COLUMN etl_run_stages.stage_order IS 'Logical step order within the pipeline workflow.';
COMMENT ON COLUMN etl_run_stages.attempt IS 'Execution attempt number for this stage within the run (1-based).';
COMMENT ON COLUMN etl_run_stages.retry_count IS 'Number of internal operation retries performed within this stage attempt.';
COMMENT ON COLUMN etl_run_stages.status IS 'Stage status: running, succeeded, failed, or skipped.';
COMMENT ON COLUMN etl_run_stages.started_at IS 'Stage start timestamp (UTC).';
COMMENT ON COLUMN etl_run_stages.finished_at IS 'Stage completion timestamp (UTC); NULL while the stage is still running.';
COMMENT ON COLUMN etl_run_stages.duration_ms IS 'Stage duration in milliseconds (computed as finished_at - started_at).';
COMMENT ON COLUMN etl_run_stages.rows_in IS 'Number of rows/items entering the stage.';
COMMENT ON COLUMN etl_run_stages.rows_out IS 'Number of rows/items successfully exiting the stage.';
COMMENT ON COLUMN etl_run_stages.rows_failed IS 'Number of rows/items that failed validation or processing in the stage.';
COMMENT ON COLUMN etl_run_stages.rows_skipped IS 'Number of rows/items intentionally skipped or filtered out in the stage.';
COMMENT ON COLUMN etl_run_stages.metrics IS 'Stage-specific metrics in JSONB format (batch size, retries, latency breakdowns).';
COMMENT ON COLUMN etl_run_stages.created_at IS 'Row insertion timestamp in the database (UTC).';

-- Comments for etl_run_errors
COMMENT ON TABLE etl_run_errors IS 'Execution errors and quarantined records for diagnostics and reprocessing.';
COMMENT ON COLUMN etl_run_errors.error_id IS 'Unique error record identifier (BIGSERIAL).';
COMMENT ON COLUMN etl_run_errors.run_id IS 'Foreign key referencing the parent run in etl_runs.';
COMMENT ON COLUMN etl_run_errors.stage_id IS 'Foreign key referencing the stage in etl_run_stages; NULL for run-level errors.';
COMMENT ON COLUMN etl_run_errors.occurred_at IS 'Timestamp when the error occurred (UTC).';
COMMENT ON COLUMN etl_run_errors.severity IS 'Severity level: warning, error, or fatal.';
COMMENT ON COLUMN etl_run_errors.quarantine IS 'true if the record was quarantined (data issue while pipeline continues); false for system/technical errors.';
COMMENT ON COLUMN etl_run_errors.truncated IS 'true if the payload was truncated by the application before database insertion.';
COMMENT ON COLUMN etl_run_errors.error_code IS 'Machine-readable error code (e.g., INVALID_PRICE, MISSING_SKU, HTTP_503).';
COMMENT ON COLUMN etl_run_errors.error_message IS 'Human-readable error description or quarantine reason.';
COMMENT ON COLUMN etl_run_errors.record_key IS 'Source business key of the offending record (SKU, part number, ID, line number).';
COMMENT ON COLUMN etl_run_errors.payload IS 'Snapshot of the offending source data (JSONB), optionally truncated on the client.';
COMMENT ON COLUMN etl_run_errors.context IS 'Technical failure context in JSONB format (file name, line number, HTTP status, exception details).';