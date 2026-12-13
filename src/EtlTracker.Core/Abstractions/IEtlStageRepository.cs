using EtlTracker.Core.Contracts;
using EtlTracker.Core.Models;

namespace EtlTracker.Core.Abstractions;

/// <summary>
/// Persistence contract for managing execution stages within an ETL run.
/// </summary>
public interface IEtlStageRepository
{
    /// <summary>Registers the start of a stage attempt.</summary>
    Task StartStageAsync(StartEtlStageCommand command, CancellationToken cancellationToken = default);

    /// <summary>Finalizes a stage attempt with status, retry count, and row metrics.</summary>
    Task CompleteStageAsync(CompleteEtlStageCommand command, CancellationToken cancellationToken = default);

    /// <summary>Retrieves a single stage attempt by identifier, or null if not found.</summary>
    Task<EtlRunStage?> GetByIdAsync(Guid stageId, CancellationToken cancellationToken = default);

    /// <summary>Retrieves all stage attempts for a given run in execution order.</summary>
    Task<IReadOnlyList<EtlRunStage>> GetByRunIdAsync(Guid runId, CancellationToken cancellationToken = default);
}
