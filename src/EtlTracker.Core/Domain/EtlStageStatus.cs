namespace EtlTracker.Core.Domain;

/// <summary>
/// Allowed execution statuses for an ETL stage attempt (<c>etl_run_stages.status</c>).
/// </summary>
public static class EtlStageStatus
{
    /// <summary>Stage attempt is currently running.</summary>
    public const string Running = "running";

    /// <summary>Stage attempt completed successfully.</summary>
    public const string Succeeded = "succeeded";

    /// <summary>Stage attempt failed.</summary>
    public const string Failed = "failed";

    /// <summary>Stage attempt was intentionally skipped.</summary>
    public const string Skipped = "skipped";
}