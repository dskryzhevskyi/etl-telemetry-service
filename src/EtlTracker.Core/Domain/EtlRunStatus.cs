namespace EtlTracker.Core.Domain;

/// <summary>
/// Allowed execution statuses for an ETL run (<c>etl_runs.status</c>).
/// </summary>
public static class EtlRunStatus
{
    /// <summary>Run is currently in progress.</summary>
    public const string Running = "running";

    /// <summary>Run completed without fatal failures.</summary>
    public const string Succeeded = "succeeded";

    /// <summary>Run failed due to an execution or system error.</summary>
    public const string Failed = "failed";

    /// <summary>Run finished with partial completion or quarantined/skipped data.</summary>
    public const string Partial = "partial";
}