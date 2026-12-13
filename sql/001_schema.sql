CREATE SCHEMA IF NOT EXISTS etl_telemetry;
SET search_path TO etl_telemetry, public;

-- 1. ETL pipeline runs
CREATE TABLE etl_runs (
    run_id              uuid            PRIMARY KEY,
    pipeline_name       text            NOT NULL,
    source_system       text            NOT NULL,
    tool_name           text            NULL,
    tool_version        text            NULL,
    environment         text            NOT NULL DEFAULT 'prod',
    status              text            NOT NULL,
    started_at          timestamptz     NOT NULL,
    finished_at         timestamptz     NULL,
    duration_ms         bigint          GENERATED ALWAYS AS (
        CASE
            WHEN finished_at IS NOT NULL
                THEN (EXTRACT(EPOCH FROM (finished_at - started_at)) * 1000)::bigint
            ELSE NULL
        END
    ) STORED,
    rows_read           bigint          NOT NULL DEFAULT 0,
    rows_written        bigint          NOT NULL DEFAULT 0,
    rows_quarantined    bigint          NOT NULL DEFAULT 0,
    trace_id            text            NULL,
    metadata            jsonb           NOT NULL DEFAULT '{}'::jsonb,
    created_at          timestamptz     NOT NULL DEFAULT now(),

    CONSTRAINT chk_etl_runs_status
        CHECK (status IN ('running', 'succeeded', 'failed', 'partial')),
    CONSTRAINT chk_etl_runs_time_order
        CHECK (finished_at IS NULL OR finished_at >= started_at),
    CONSTRAINT chk_etl_runs_counts_non_negative
        CHECK (rows_read >= 0 AND rows_written >= 0 AND rows_quarantined >= 0)
);

-- 2. Execution stages within a run
CREATE TABLE etl_run_stages (
    stage_id            uuid            PRIMARY KEY,
    run_id              uuid            NOT NULL REFERENCES etl_runs(run_id) ON DELETE CASCADE,
    stage_name          text            NOT NULL,
    stage_order         integer         NOT NULL DEFAULT 0,
    attempt             integer         NOT NULL DEFAULT 1,
    retry_count         integer         NOT NULL DEFAULT 0,
    status              text            NOT NULL,
    started_at          timestamptz     NOT NULL,
    finished_at         timestamptz     NULL,
    duration_ms         bigint          GENERATED ALWAYS AS (
        CASE
            WHEN finished_at IS NOT NULL
                THEN (EXTRACT(EPOCH FROM (finished_at - started_at)) * 1000)::bigint
            ELSE NULL
        END
    ) STORED,
    rows_in             bigint          NOT NULL DEFAULT 0,
    rows_out            bigint          NOT NULL DEFAULT 0,
    rows_failed         bigint          NOT NULL DEFAULT 0,
    rows_skipped        bigint          NOT NULL DEFAULT 0,
    metrics             jsonb           NOT NULL DEFAULT '{}'::jsonb,
    created_at          timestamptz     NOT NULL DEFAULT now(),

    CONSTRAINT uq_etl_run_stages_run_stage_attempt
        UNIQUE (run_id, stage_name, attempt),
    CONSTRAINT chk_etl_run_stages_attempt_positive
        CHECK (attempt >= 1),
    CONSTRAINT chk_etl_run_stages_retry_non_negative
        CHECK (retry_count >= 0),
    CONSTRAINT chk_etl_run_stages_status
        CHECK (status IN ('running', 'succeeded', 'failed', 'skipped')),
    CONSTRAINT chk_etl_run_stages_time_order
        CHECK (finished_at IS NULL OR finished_at >= started_at),
    CONSTRAINT chk_etl_run_stages_counts_non_negative
        CHECK (rows_in >= 0 AND rows_out >= 0 AND rows_failed >= 0 AND rows_skipped >= 0)
);

-- 3. Execution errors and quarantined records
CREATE TABLE etl_run_errors (
    error_id            bigserial       PRIMARY KEY,
    run_id              uuid            NOT NULL REFERENCES etl_runs(run_id) ON DELETE CASCADE,
    stage_id            uuid            NULL REFERENCES etl_run_stages(stage_id) ON DELETE SET NULL,
    occurred_at         timestamptz     NOT NULL DEFAULT now(),
    severity            text            NOT NULL DEFAULT 'error',
    quarantine          boolean         NOT NULL DEFAULT false,
    truncated           boolean         NOT NULL DEFAULT false,
    error_code          text            NULL,
    error_message       text            NOT NULL,
    record_key          text            NULL,
    payload             jsonb           NOT NULL DEFAULT '{}'::jsonb,
    context             jsonb           NOT NULL DEFAULT '{}'::jsonb,

    CONSTRAINT chk_etl_run_errors_severity
        CHECK (severity IN ('warning', 'error', 'fatal'))
);

-- Indexes for etl_runs
CREATE INDEX idx_etl_runs_pipeline_started
    ON etl_runs (pipeline_name, started_at DESC);

CREATE INDEX idx_etl_runs_tool_version
    ON etl_runs (tool_name, tool_version, started_at DESC)
    WHERE tool_name IS NOT NULL;

CREATE INDEX idx_etl_runs_status_started
    ON etl_runs (status, started_at DESC);

CREATE INDEX idx_etl_runs_trace_id
    ON etl_runs (trace_id)
    WHERE trace_id IS NOT NULL;

CREATE INDEX idx_etl_runs_metadata_gin
    ON etl_runs USING gin (metadata jsonb_path_ops);

-- Indexes for etl_run_stages
CREATE INDEX idx_etl_run_stages_run_order
    ON etl_run_stages (run_id, stage_order, attempt, started_at);

CREATE INDEX idx_etl_run_stages_name_status
    ON etl_run_stages (stage_name, status, started_at DESC);

CREATE INDEX idx_etl_run_stages_retries
    ON etl_run_stages (run_id, retry_count DESC)
    WHERE retry_count > 0 OR attempt > 1;

CREATE INDEX idx_etl_run_stages_metrics_gin
    ON etl_run_stages USING gin (metrics jsonb_path_ops);

-- Indexes for etl_run_errors
CREATE INDEX idx_etl_run_errors_run_occurred
    ON etl_run_errors (run_id, occurred_at DESC);

CREATE INDEX idx_etl_run_errors_stage_occurred
    ON etl_run_errors (stage_id, occurred_at DESC)
    WHERE stage_id IS NOT NULL;

CREATE INDEX idx_etl_run_errors_quarantine_occurred
    ON etl_run_errors (quarantine, occurred_at DESC)
    WHERE quarantine = true;

CREATE INDEX idx_etl_run_errors_code_occurred
    ON etl_run_errors (error_code, occurred_at DESC)
    WHERE error_code IS NOT NULL;

CREATE INDEX idx_etl_run_errors_payload_gin
    ON etl_run_errors USING gin (payload jsonb_path_ops);

CREATE INDEX idx_etl_run_errors_context_gin
    ON etl_run_errors USING gin (context jsonb_path_ops);
