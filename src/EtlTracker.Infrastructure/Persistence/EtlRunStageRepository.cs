using System.Data;
using Dapper;
using EtlTracker.Core.Abstractions;
using EtlTracker.Core.Contracts;
using EtlTracker.Core.Models;
using Npgsql;

namespace EtlTracker.Infrastructure.Persistence;

/// <summary>
/// PostgreSQL implementation of <see cref="IEtlStageRepository"/> using Dapper and <see cref="NpgsqlDataSource"/>.
/// </summary>
/// <param name="dataSource">Thread-safe PostgreSQL data source managing connection pooling.</param>
public sealed class EtlRunStageRepository(NpgsqlDataSource dataSource) : IEtlStageRepository
{
    /// <summary>
    /// Inserts a new stage attempt record with status <c>running</c>.
    /// </summary>
    public async Task StartStageAsync(StartEtlStageCommand command, CancellationToken cancellationToken = default)
    {
        const string sql = """
            INSERT INTO etl_telemetry.etl_run_stages (
                stage_id,
                run_id,
                stage_name,
                stage_order,
                attempt,
                retry_count,
                status,
                started_at,
                metrics
            )
            VALUES (
                @StageId,
                @RunId,
                @StageName,
                @StageOrder,
                @Attempt,
                @RetryCount,
                'running',
                @StartedAt,
                @MetricsJson::jsonb
            );
            """;

        var metricsJson = string.IsNullOrWhiteSpace(command.MetricsJson) ? "{}" : command.MetricsJson;

        var parameters = new DynamicParameters();
        parameters.Add("StageId", command.StageId, DbType.Guid);
        parameters.Add("RunId", command.RunId, DbType.Guid);
        parameters.Add("StageName", command.StageName, DbType.String);
        parameters.Add("StageOrder", command.StageOrder, DbType.Int32);
        parameters.Add("Attempt", command.Attempt, DbType.Int32);
        parameters.Add("RetryCount", command.RetryCount, DbType.Int32);
        parameters.Add("StartedAt", command.StartedAt.UtcDateTime, DbType.DateTime);
        parameters.Add("MetricsJson", metricsJson, DbType.String);

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(sql, parameters, cancellationToken: cancellationToken));
    }

    /// <summary>
    /// Updates an existing stage attempt with its final status, completion timestamp, retries, and row counters.
    /// </summary>
    public async Task CompleteStageAsync(CompleteEtlStageCommand command, CancellationToken cancellationToken = default)
    {
        const string sql = """
            UPDATE etl_telemetry.etl_run_stages
            SET
                status = @FinalStatus,
                finished_at = @FinishedAt,
                retry_count = @RetryCount,
                rows_in = @RowsIn,
                rows_out = @RowsOut,
                rows_failed = @RowsFailed,
                rows_skipped = @RowsSkipped,
                metrics = COALESCE(@MetricsJson::jsonb, metrics)
            WHERE stage_id = @StageId;
            """;

        var metricsJson = string.IsNullOrWhiteSpace(command.MetricsJson) ? null : command.MetricsJson;

        var parameters = new DynamicParameters();
        parameters.Add("StageId", command.StageId, DbType.Guid);
        parameters.Add("FinalStatus", command.FinalStatus, DbType.String);
        parameters.Add("FinishedAt", command.FinishedAt.UtcDateTime, DbType.DateTime);
        parameters.Add("RetryCount", command.RetryCount, DbType.Int32);
        parameters.Add("RowsIn", command.RowsIn, DbType.Int64);
        parameters.Add("RowsOut", command.RowsOut, DbType.Int64);
        parameters.Add("RowsFailed", command.RowsFailed, DbType.Int64);
        parameters.Add("RowsSkipped", command.RowsSkipped, DbType.Int64);
        parameters.Add("MetricsJson", metricsJson, DbType.String);

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(sql, parameters, cancellationToken: cancellationToken));
    }

    /// <summary>
    /// Fetches a single stage attempt by <paramref name="stageId"/>, or <c>null</c> if not found.
    /// </summary>
    public async Task<EtlRunStage?> GetByIdAsync(Guid stageId, CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT
                stage_id      AS StageId,
                run_id        AS RunId,
                stage_name    AS StageName,
                stage_order   AS StageOrder,
                attempt       AS Attempt,
                retry_count   AS RetryCount,
                status        AS Status,
                started_at    AS StartedAt,
                finished_at   AS FinishedAt,
                duration_ms   AS DurationMs,
                rows_in       AS RowsIn,
                rows_out      AS RowsOut,
                rows_failed   AS RowsFailed,
                rows_skipped  AS RowsSkipped,
                metrics::text AS MetricsJson,
                created_at    AS CreatedAt
            FROM etl_telemetry.etl_run_stages
            WHERE stage_id = @StageId;
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.QuerySingleOrDefaultAsync<EtlRunStage>(
            new CommandDefinition(sql, new { StageId = stageId }, cancellationToken: cancellationToken));
    }

    /// <summary>
    /// Returns all stage attempts for <paramref name="runId"/> ordered by <c>stage_order</c>, <c>attempt</c>, and <c>started_at</c>.
    /// </summary>
    public async Task<IReadOnlyList<EtlRunStage>> GetByRunIdAsync(Guid runId, CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT
                stage_id      AS StageId,
                run_id        AS RunId,
                stage_name    AS StageName,
                stage_order   AS StageOrder,
                attempt       AS Attempt,
                retry_count   AS RetryCount,
                status        AS Status,
                started_at    AS StartedAt,
                finished_at   AS FinishedAt,
                duration_ms   AS DurationMs,
                rows_in       AS RowsIn,
                rows_out      AS RowsOut,
                rows_failed   AS RowsFailed,
                rows_skipped  AS RowsSkipped,
                metrics::text AS MetricsJson,
                created_at    AS CreatedAt
            FROM etl_telemetry.etl_run_stages
            WHERE run_id = @RunId
            ORDER BY stage_order, attempt, started_at;
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<EtlRunStage>(
            new CommandDefinition(sql, new { RunId = runId }, cancellationToken: cancellationToken));
        return rows.AsList();
    }
}
