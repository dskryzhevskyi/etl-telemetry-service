using System.Data;
using Dapper;
using EtlTracker.Core.Abstractions;
using EtlTracker.Core.Contracts;
using EtlTracker.Core.Models;
using Npgsql;
using NpgsqlTypes;

namespace EtlTracker.Infrastructure.Persistence;

/// <summary>
/// PostgreSQL implementation of <see cref="IEtlErrorRepository"/> using Dapper and <see cref="NpgsqlDataSource"/>.
/// </summary>
/// <param name="dataSource">Thread-safe PostgreSQL data source managing connection pooling.</param>
public sealed class EtlRunErrorRepository(NpgsqlDataSource dataSource) : IEtlErrorRepository
{
    private const string InsertSql = """
        INSERT INTO etl_telemetry.etl_run_errors (
            run_id,
            stage_id,
            occurred_at,
            severity,
            quarantine,
            truncated,
            error_code,
            error_message,
            record_key,
            payload,
            context
        )
        VALUES (
            @RunId,
            @StageId,
            @OccurredAt,
            @Severity,
            @Quarantine,
            @Truncated,
            @ErrorCode,
            @ErrorMessage,
            @RecordKey,
            @PayloadJson::jsonb,
            @ContextJson::jsonb
        );
        """;

    private const string CopySql = """
        COPY etl_telemetry.etl_run_errors (
            run_id,
            stage_id,
            occurred_at,
            severity,
            quarantine,
            truncated,
            error_code,
            error_message,
            record_key,
            payload,
            context
        ) FROM STDIN (FORMAT BINARY);
        """;

    /// <summary>
    /// Persists a single error or quarantined record, enforcing payload size limits.
    /// </summary>
    public async Task AddErrorAsync(RecordEtlErrorCommand command, CancellationToken cancellationToken = default)
    {
        var normalized = NormalizeCommand(command);

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(
            new CommandDefinition(InsertSql, BuildParameters(normalized), cancellationToken: cancellationToken));
    }

    /// <summary>
    /// Persists a batch of errors or quarantined records using Npgsql binary COPY.
    /// </summary>
    public async Task AddErrorsBatchAsync(
        IEnumerable<RecordEtlErrorCommand> commands,
        CancellationToken cancellationToken = default)
    {
        var list = commands.ToList();
        if (list.Count == 0)
        {
            return;
        }

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var importer = await connection.BeginBinaryImportAsync(CopySql, cancellationToken);

        foreach (var rawCommand in list)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var command = NormalizeCommand(rawCommand);

            await importer.StartRowAsync(cancellationToken);
            await importer.WriteAsync(command.RunId, NpgsqlDbType.Uuid, cancellationToken);

            if (command.StageId.HasValue)
            {
                await importer.WriteAsync(command.StageId.Value, NpgsqlDbType.Uuid, cancellationToken);
            }
            else
            {
                await importer.WriteNullAsync(cancellationToken);
            }

            await importer.WriteAsync(command.OccurredAt.UtcDateTime, NpgsqlDbType.TimestampTz, cancellationToken);
            await importer.WriteAsync(command.Severity, NpgsqlDbType.Text, cancellationToken);
            await importer.WriteAsync(command.Quarantine, NpgsqlDbType.Boolean, cancellationToken);
            await importer.WriteAsync(command.Truncated, NpgsqlDbType.Boolean, cancellationToken);

            if (command.ErrorCode is not null)
            {
                await importer.WriteAsync(command.ErrorCode, NpgsqlDbType.Text, cancellationToken);
            }
            else
            {
                await importer.WriteNullAsync(cancellationToken);
            }

            await importer.WriteAsync(command.ErrorMessage, NpgsqlDbType.Text, cancellationToken);

            if (command.RecordKey is not null)
            {
                await importer.WriteAsync(command.RecordKey, NpgsqlDbType.Text, cancellationToken);
            }
            else
            {
                await importer.WriteNullAsync(cancellationToken);
            }

            await importer.WriteAsync(command.PayloadJson, NpgsqlDbType.Jsonb, cancellationToken);
            await importer.WriteAsync(command.ContextJson, NpgsqlDbType.Jsonb, cancellationToken);
        }

        await importer.CompleteAsync(cancellationToken);
    }

    /// <summary>
    /// Retrieves error and quarantine records for <paramref name="runId"/>, optionally filtered by <paramref name="quarantineOnly"/>.
    /// </summary>
    public async Task<IReadOnlyList<EtlRunError>> GetByRunIdAsync(
        Guid runId,
        bool? quarantineOnly = null,
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT
                error_id      AS ErrorId,
                run_id        AS RunId,
                stage_id      AS StageId,
                occurred_at   AS OccurredAt,
                severity      AS Severity,
                quarantine    AS Quarantine,
                truncated     AS Truncated,
                error_code    AS ErrorCode,
                error_message AS ErrorMessage,
                record_key    AS RecordKey,
                payload::text AS PayloadJson,
                context::text AS ContextJson
            FROM etl_telemetry.etl_run_errors
            WHERE run_id = @RunId
              AND (@QuarantineOnly IS NULL OR quarantine = @QuarantineOnly)
            ORDER BY occurred_at DESC, error_id DESC;
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<EtlRunError>(
            new CommandDefinition(
                sql,
                new { RunId = runId, QuarantineOnly = quarantineOnly },
                cancellationToken: cancellationToken));
        return rows.AsList();
    }

    private static RecordEtlErrorCommand NormalizeCommand(RecordEtlErrorCommand command)
    {
        var (payloadJson, wasTruncated) = PayloadTruncator.TruncateToUtf8Bytes(command.PayloadJson);
        string contextJson = string.IsNullOrWhiteSpace(command.ContextJson) ? "{}" : command.ContextJson;

        return command with
        {
            Quarantine = command.Quarantine || command.RecordKey is not null,
            Truncated = command.Truncated || wasTruncated,
            PayloadJson = payloadJson,
            ContextJson = contextJson
        };
    }

    private static DynamicParameters BuildParameters(RecordEtlErrorCommand command)
    {
        var parameters = new DynamicParameters();
        parameters.Add("RunId", command.RunId, DbType.Guid);
        parameters.Add("StageId", command.StageId, DbType.Guid);
        parameters.Add("OccurredAt", command.OccurredAt.UtcDateTime, DbType.DateTime);
        parameters.Add("Severity", command.Severity, DbType.String);
        parameters.Add("Quarantine", command.Quarantine, DbType.Boolean);
        parameters.Add("Truncated", command.Truncated, DbType.Boolean);
        parameters.Add("ErrorCode", command.ErrorCode, DbType.String);
        parameters.Add("ErrorMessage", command.ErrorMessage, DbType.String);
        parameters.Add("RecordKey", command.RecordKey, DbType.String);
        parameters.Add("PayloadJson", new NpgsqlParameter("PayloadJson", NpgsqlDbType.Jsonb)
        {
            Value = command.PayloadJson
        });
        parameters.Add("ContextJson", new NpgsqlParameter("ContextJson", NpgsqlDbType.Jsonb)
        {
            Value = command.ContextJson
        });
        return parameters;
    }
}