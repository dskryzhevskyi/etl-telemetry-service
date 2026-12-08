using EtlTracker.Core.Contracts;
using EtlTracker.Core.Models;

namespace EtlTracker.Core.Abstractions;

/// <summary>
/// Persistence contract for recording execution errors and quarantined records.
/// </summary>
public interface IEtlErrorRepository
{
    /// <summary>Persists a single error or quarantined record.</summary>
    Task AddErrorAsync(RecordEtlErrorCommand command, CancellationToken cancellationToken = default);

    /// <summary>Persists a batch of errors or quarantined records.</summary>
    Task AddErrorsBatchAsync(IEnumerable<RecordEtlErrorCommand> commands, CancellationToken cancellationToken = default);

    /// <summary>Retrieves error and quarantine entries for a run, optionally filtered by quarantine flag.</summary>
    Task<IReadOnlyList<EtlRunError>> GetByRunIdAsync(
        Guid runId,
        bool? quarantineOnly = null,
        CancellationToken cancellationToken = default);
}