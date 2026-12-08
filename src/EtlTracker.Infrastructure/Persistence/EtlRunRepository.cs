using System.Data;
using Dapper;
using EtlTracker.Core.Abstractions;
using EtlTracker.Core.Contracts;
using EtlTracker.Core.Models;
using Npgsql;
using NpgsqlTypes;

namespace EtlTracker.Infrastructure.Persistence;

/// <summary>
/// PostgreSQL implementation of <see cref="IEtlRunRepository"/> using Dapper and <see cref="NpgsqlDataSource"/>.
/// </summary>
/// <param name="dataSource">Thread-safe PostgreSQL data source managing connection pooling.</param>
public sealed class EtlRunRepository(NpgsqlDataSource dataSource) : IEtlRunRepository
{
    /// <summary>
    /// Inserts a new ETL run record with status <c>running</c>.
    /// </summary>
    public async Task StartRunAsync(StartEtlRunCommand command, CancellationToken cancellationToken = default)
    {
        const string sql = """
            INSERT INTO etl_telemetry.etl_runs (
                run_id,
                pipeline_name,
                source_system,
                tool_name,
                tool_version,
                environment,
                status,
                started_at,
                trace_id,
                metadata
            )
            VALUES (
                @RunId,
                @PipelineName,
                @SourceSystem,
                @ToolName,
                @ToolVersion,
                @Environment,
                'running',
                @StartedAt,
                @TraceId,
                @MetadataJson::jsonb
            );
            """;

        var parameters = new DynamicParameters();
        parameters.Add("RunId", command.RunId, DbType.Guid);
        parameters.Add("PipelineName", command.PipelineName, DbType.String);
        parameters.Add("SourceSystem", command.SourceSystem, DbType.String);
        parameters.Add("ToolName", command.ToolName, DbType.String);
        parameters.Add("ToolVersion", command.ToolVersion, DbType.String);
        parameters.Add("Environment", command.Environment, DbType.String);
        parameters.Add("StartedAt", command.StartedAt.UtcDateTime, DbType.DateTime);
        parameters.Add("TraceId", command.TraceId, DbType.String);
        parameters.Add("MetadataJson", new NpgsqlParameter("MetadataJson", NpgsqlDbType.Jsonb)
        {
            Value = string.IsNullOrWhiteSpace(command.MetadataJson) ? "{}" : command.MetadataJson
        });

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(sql, parameters, cancellationToken: cancellationToken));
    }

    /// <summary>
    /// Updates an existing ETL run with its final status, completion timestamp, row counters, and optional metadata.
    /// </summary>
    public async Task CompleteRunAsync(CompleteEtlRunCommand command, CancellationToken cancellationToken = default)
    {
        const string sql = """
            UPDATE etl_telemetry.etl_runs
            SET
                status = @FinalStatus,
                finished_at = @FinishedAt,
                rows_read = @RowsRead,
                rows_written = @RowsWritten,
                rows_quarantined = @RowsQuarantined,
                metadata = COALESCE(@MetadataJson::jsonb, metadata)
            WHERE run_id = @RunId;
            """;

        var parameters = new DynamicParameters();
        parameters.Add("RunId", command.RunId, DbType.Guid);
        parameters.Add("FinalStatus", command.FinalStatus, DbType.String);
        parameters.Add("FinishedAt", command.FinishedAt.UtcDateTime, DbType.DateTime);
        parameters.Add("RowsRead", command.RowsRead, DbType.Int64);
        parameters.Add("RowsWritten", command.RowsWritten, DbType.Int64);
        parameters.Add("RowsQuarantined", command.RowsQuarantined, DbType.Int64);
        parameters.Add("MetadataJson", new NpgsqlParameter("MetadataJson", NpgsqlDbType.Jsonb)
        {
            Value = command.MetadataJson is null ? DBNull.Value : command.MetadataJson
        });

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(sql, parameters, cancellationToken: cancellationToken));
    }

    /// <summary>
    /// Fetches a single ETL run by <paramref name="runId"/>, or <c>null</c> if not found.
    /// </summary>
    public async Task<EtlRun?> GetByIdAsync(Guid runId, CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT
                run_id           AS RunId,
                pipeline_name    AS PipelineName,
                source_system    AS SourceSystem,
                tool_name        AS ToolName,
                tool_version     AS ToolVersion,
                environment      AS Environment,
                status           AS Status,
                started_at       AS StartedAt,
                finished_at      AS FinishedAt,
                duration_ms      AS DurationMs,
                rows_read        AS RowsRead,
                rows_written     AS RowsWritten,
                rows_quarantined AS RowsQuarantined,
                trace_id         AS TraceId,
                metadata::text   AS MetadataJson,
                created_at       AS CreatedAt
            FROM etl_telemetry.etl_runs
            WHERE run_id = @RunId;
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.QuerySingleOrDefaultAsync<EtlRun>(
            new CommandDefinition(sql, new { RunId = runId }, cancellationToken: cancellationToken));
    }
}