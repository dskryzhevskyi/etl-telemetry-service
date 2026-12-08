namespace EtlTracker.Core.Contracts;

/// <summary>
/// Command used to register the start of a new ETL run.
/// </summary>
/// <param name="RunId">Unique run identifier (UUID) generated before starting execution.</param>
/// <param name="PipelineName">Logical pipeline or business process name (e.g., catalog_import).</param>
/// <param name="SourceSystem">Data source identifier (vendor, catalog, API, ERP, etc.).</param>
/// <param name="ToolName">Name of the executed CLI utility, worker, or service (e.g., KeystoneImport).</param>
/// <param name="ToolVersion">Tool or build version used to track releases and regressions.</param>
/// <param name="Environment">Execution environment (dev, staging, prod).</param>
/// <param name="StartedAt">Actual run start timestamp (UTC).</param>
/// <param name="TraceId">Optional distributed tracing identifier (OpenTelemetry).</param>
/// <param name="MetadataJson">Optional structured run metadata as a JSONB document; defaults to "{}".</param>
public sealed record StartEtlRunCommand(
    Guid RunId,
    string PipelineName,
    string SourceSystem,
    string? ToolName,
    string? ToolVersion,
    string Environment,
    DateTimeOffset StartedAt,
    string? TraceId = null,
    string MetadataJson = "{}"
);