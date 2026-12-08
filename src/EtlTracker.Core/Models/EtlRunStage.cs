namespace EtlTracker.Core.Models;

/// <summary>
/// Represents an execution stage within an ETL run, including attempts, retries, and row counters.
/// </summary>
/// <param name="StageId">Unique stage execution record identifier (UUID).</param>
/// <param name="RunId">Foreign key referencing the parent run in etl_runs.</param>
/// <param name="StageName">Stage name (e.g., extract, parse, normalize, load).</param>
/// <param name="StageOrder">Logical step order within the pipeline workflow.</param>
/// <param name="Attempt">Execution attempt number for this stage within the run (1-based).</param>
/// <param name="RetryCount">Number of internal operation retries performed within this stage attempt.</param>
/// <param name="Status">Stage status: running, succeeded, failed, or skipped.</param>
/// <param name="StartedAt">Stage start timestamp (UTC).</param>
/// <param name="FinishedAt">Stage completion timestamp (UTC); null while the stage is still running.</param>
/// <param name="DurationMs">Stage duration in milliseconds (computed in PostgreSQL from FinishedAt and StartedAt).</param>
/// <param name="RowsIn">Number of rows or items entering the stage.</param>
/// <param name="RowsOut">Number of rows or items successfully exiting the stage.</param>
/// <param name="RowsFailed">Number of rows or items that failed validation or processing in the stage.</param>
/// <param name="RowsSkipped">Number of rows or items intentionally skipped or filtered out in the stage.</param>
/// <param name="MetricsJson">Stage-specific metrics as a JSONB document (batch size, retries, latency breakdowns).</param>
/// <param name="CreatedAt">Row insertion timestamp in the database (UTC).</param>
public sealed record EtlRunStage(
    Guid StageId,
    Guid RunId,
    string StageName,
    int StageOrder,
    int Attempt,
    int RetryCount,
    string Status,
    DateTimeOffset StartedAt,
    DateTimeOffset? FinishedAt,
    long? DurationMs,
    long RowsIn,
    long RowsOut,
    long RowsFailed,
    long RowsSkipped,
    string MetricsJson,
    DateTimeOffset CreatedAt
);