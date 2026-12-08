namespace EtlTracker.Core.Domain;

/// <summary>
/// Allowed severity levels for logged errors and quarantined records (<c>etl_run_errors.severity</c>).
/// </summary>
public static class EtlErrorSeverity
{
    /// <summary>Non-blocking anomaly or soft warning.</summary>
    public const string Warning = "warning";

    /// <summary>Standard error or record-level quarantine event.</summary>
    public const string Error = "error";

    /// <summary>Critical failure halting the stage or run.</summary>
    public const string Fatal = "fatal";
}