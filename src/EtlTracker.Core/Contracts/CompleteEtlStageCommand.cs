namespace EtlTracker.Core.Contracts;

/// <summary>
/// Command used to finalize an ETL stage attempt with status, retries, and row counts.
/// </summary>
/// <param name="StageId">Identifier of the stage attempt being finalized.</param>
/// <param name="FinalStatus">Final stage status: succeeded, failed, or skipped.</param>
/// <param name="FinishedAt">Stage completion timestamp (UTC); must be greater than or equal to StartedAt.</param>
/// <param name="RetryCount">Total number of internal operation retries performed within this stage attempt.</param>
/// <param name="RowsIn">Number of rows or items entering the stage.</param>
/// <param name="RowsOut">Number of rows or items successfully exiting the stage.</param>
/// <param name="RowsFailed">Number of rows or items that failed validation or processing in the stage.</param>
/// <param name="RowsSkipped">Number of rows or items intentionally skipped or filtered out in the stage.</param>
/// <param name="MetricsJson">Optional final stage metrics as a JSONB document; if null, existing metrics are kept.</param>
public sealed record CompleteEtlStageCommand(
    Guid StageId,
    string FinalStatus,
    DateTimeOffset FinishedAt,
    int RetryCount,
    long RowsIn,
    long RowsOut,
    long RowsFailed,
    long RowsSkipped,
    string? MetricsJson = null
);