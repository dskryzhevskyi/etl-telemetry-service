using EtlTracker.Core.Domain;

namespace EtlTracker.Core.Contracts;

/// <summary>
/// Command used to record a technical error or a quarantined record.
/// </summary>
/// <param name="RunId">Parent run identifier in etl_runs.</param>
/// <param name="StageId">Optional stage identifier in etl_run_stages; null for run-level errors.</param>
/// <param name="OccurredAt">Timestamp when the error occurred (UTC).</param>
/// <param name="Severity">Severity level: warning, error, or fatal.</param>
/// <param name="Quarantine">True if the record was quarantined (data issue while pipeline continues); false for system/technical errors.</param>
/// <param name="Truncated">True if PayloadJson was truncated before database insertion.</param>
/// <param name="ErrorCode">Optional machine-readable error code (e.g., INVALID_PRICE, MISSING_SKU, HTTP_503).</param>
/// <param name="ErrorMessage">Human-readable error description or quarantine reason.</param>
/// <param name="RecordKey">Optional source business key of the offending record (SKU, part number, ID, line number).</param>
/// <param name="PayloadJson">Snapshot of the offending source data as JSONB; defaults to "{}".</param>
/// <param name="ContextJson">Technical failure context as JSONB; defaults to "{}".</param>
public sealed record RecordEtlErrorCommand(
    Guid RunId,
    Guid? StageId,
    DateTimeOffset OccurredAt,
    string Severity,
    bool Quarantine,
    bool Truncated,
    string? ErrorCode,
    string ErrorMessage,
    string? RecordKey,
    string PayloadJson = "{}",
    string ContextJson = "{}"
)
{
    /// <summary>
    /// Creates a command for a quarantined data record while pipeline execution continues.
    /// </summary>
    public static RecordEtlErrorCommand QuarantineItem(
        Guid RunId,
        Guid? StageId,
        DateTimeOffset OccurredAt,
        string? ErrorCode,
        string ErrorMessage,
        string? RecordKey,
        string PayloadJson = "{}",
        string ContextJson = "{}",
        bool Truncated = false,
        string Severity = EtlErrorSeverity.Error) =>
        new(
            RunId,
            StageId,
            OccurredAt,
            Severity,
            Quarantine: true,
            Truncated,
            ErrorCode,
            ErrorMessage,
            RecordKey,
            PayloadJson,
            ContextJson);

    /// <summary>
    /// Creates a command for a system or infrastructure error not tied to a single source record.
    /// </summary>
    public static RecordEtlErrorCommand SystemError(
        Guid RunId,
        Guid? StageId,
        DateTimeOffset OccurredAt,
        string? ErrorCode,
        string ErrorMessage,
        string ContextJson = "{}",
        string Severity = EtlErrorSeverity.Error) =>
        new(
            RunId,
            StageId,
            OccurredAt,
            Severity,
            Quarantine: false,
            Truncated: false,
            ErrorCode,
            ErrorMessage,
            RecordKey: null,
            PayloadJson: "{}",
            ContextJson);
}