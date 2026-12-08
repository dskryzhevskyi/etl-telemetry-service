namespace EtlTracker.Core.Models;

/// <summary>
/// Represents a technical execution error or a quarantined record for diagnostics and reprocessing.
/// </summary>
/// <param name="ErrorId">Unique error record identifier (BIGSERIAL).</param>
/// <param name="RunId">Foreign key referencing the parent run in etl_runs.</param>
/// <param name="StageId">Foreign key referencing the stage in etl_run_stages; null for run-level errors.</param>
/// <param name="OccurredAt">Timestamp when the error occurred (UTC).</param>
/// <param name="Severity">Severity level: warning, error, or fatal.</param>
/// <param name="Quarantine">True if the record was quarantined (data issue while pipeline continues); false for system/technical errors.</param>
/// <param name="Truncated">True if PayloadJson was truncated by the application before database insertion.</param>
/// <param name="ErrorCode">Machine-readable error code (e.g., INVALID_PRICE, MISSING_SKU, HTTP_503).</param>
/// <param name="ErrorMessage">Human-readable error description or quarantine reason.</param>
/// <param name="RecordKey">Source business key of the offending record (SKU, part number, ID, line number).</param>
/// <param name="PayloadJson">Snapshot of the offending source data as JSONB, optionally truncated on the client.</param>
/// <param name="ContextJson">Technical failure context as JSONB (file name, line number, HTTP status, exception details).</param>
public sealed record EtlRunError(
    long ErrorId,
    Guid RunId,
    Guid? StageId,
    DateTimeOffset OccurredAt,
    string Severity,
    bool Quarantine,
    bool Truncated,
    string? ErrorCode,
    string ErrorMessage,
    string? RecordKey,
    string PayloadJson,
    string ContextJson
);