namespace EtlTracker.Core.Contracts;

/// <summary>
/// Command used to finalize an existing ETL run with final status and row counters.
/// </summary>
/// <param name="RunId">Identifier of the run being finalized.</param>
/// <param name="FinalStatus">Final run status: succeeded, failed, or partial.</param>
/// <param name="FinishedAt">Run completion timestamp (UTC); must be greater than or equal to StartedAt.</param>
/// <param name="RowsRead">Total number of records read or fetched from the source during the run.</param>
/// <param name="RowsWritten">Total number of records successfully written or applied to the target store.</param>
/// <param name="RowsQuarantined">Total number of records routed to quarantine due to data or validation errors.</param>
/// <param name="MetadataJson">Optional updated JSONB metadata; if null, existing metadata is kept.</param>
public sealed record CompleteEtlRunCommand(
    Guid RunId,
    string FinalStatus,
    DateTimeOffset FinishedAt,
    long RowsRead,
    long RowsWritten,
    long RowsQuarantined,
    string? MetadataJson = null
);