namespace EtlTracker.Core.Contracts;

/// <summary>
/// Command used to register the start of an ETL stage attempt.
/// </summary>
/// <param name="StageId">Unique stage execution record identifier (UUID).</param>
/// <param name="RunId">Parent run identifier in etl_runs.</param>
/// <param name="StageName">Stage name (e.g., extract, parse, normalize, load).</param>
/// <param name="StageOrder">Logical step order within the pipeline workflow.</param>
/// <param name="Attempt">Execution attempt number for this stage within the run (1-based).</param>
/// <param name="RetryCount">Initial internal retry count for this attempt; defaults to 0.</param>
/// <param name="StartedAt">Stage start timestamp (UTC).</param>
/// <param name="MetricsJson">Initial stage metrics as a JSONB document; defaults to "{}".</param>
public sealed record StartEtlStageCommand(
    Guid StageId,
    Guid RunId,
    string StageName,
    int StageOrder,
    int Attempt,
    int RetryCount,
    DateTimeOffset StartedAt,
    string MetricsJson = "{}"
);