using EtlTracker.Core.Contracts;
using EtlTracker.Core.Models;

namespace EtlTracker.Core.Abstractions;

/// <summary>
/// Persistence contract for managing ETL execution runs.
/// </summary>
public interface IEtlRunRepository
{
    /// <summary>Registers a new ETL run with status <c>running</c>.</summary>
    Task StartRunAsync(StartEtlRunCommand command, CancellationToken cancellationToken = default);

    /// <summary>Finalizes an ETL run with its outcome status and row counters.</summary>
    Task CompleteRunAsync(CompleteEtlRunCommand command, CancellationToken cancellationToken = default);

    /// <summary>Retrieves a single ETL run by identifier, or null if not found.</summary>
    Task<EtlRun?> GetByIdAsync(Guid runId, CancellationToken cancellationToken = default);
}