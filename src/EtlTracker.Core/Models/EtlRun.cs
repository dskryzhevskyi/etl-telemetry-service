namespace EtlTracker.Core.Models;

/// <summary>
/// Represents an ETL pipeline execution run and its aggregated outcome metrics.
/// </summary>
/// <param name="RunId">Unique run identifier (UUID), generated at execution start.</param>
/// <param name="PipelineName">Logical pipeline or business process name (e.g., catalog_import).</param>
/// <param name="SourceSystem">Data source identifier (vendor, catalog, API, ERP, etc.).</param>
/// <param name="ToolName">Name of the executed CLI utility, worker, or service (e.g., KeystoneImport).</param>
/// <param name="ToolVersion">Tool or build version used to track releases and regressions.</param>
/// <param name="Environment">Execution environment (dev, staging, prod).</param>
/// <param name="Status">Run status: running, succeeded, failed, or partial.</param>
/// <param name="StartedAt">Actual run start timestamp (UTC).</param>
/// <param name="FinishedAt">Run completion timestamp (UTC); null while the run is still in progress.</param>
/// <param name="DurationMs">Run duration in milliseconds (computed in PostgreSQL from FinishedAt and StartedAt).</param>
/// <param name="RowsRead">Total number of records read or fetched from the source during the run.</param>
/// <param name="RowsWritten">Total number of records successfully written or applied to the target store.</param>
/// <param name="RowsQuarantined">Total number of records routed to quarantine due to data or validation errors.</param>
/// <param name="TraceId">Distributed tracing identifier (OpenTelemetry) linking the run to traces and logs.</param>
/// <param name="MetadataJson">Additional structured run metadata as a JSONB document (launch parameters, files, batches).</param>
/// <param name="CreatedAt">Row insertion timestamp in the database (UTC).</param>
public sealed record EtlRun(
    Guid RunId,
    string PipelineName,
    string SourceSystem,
    string? ToolName,
    string? ToolVersion,
    string Environment,
    string Status,
    DateTimeOffset StartedAt,
    DateTimeOffset? FinishedAt,
    long? DurationMs,
    long RowsRead,
    long RowsWritten,
    long RowsQuarantined,
    string? TraceId,
    string MetadataJson,
    DateTimeOffset CreatedAt
);