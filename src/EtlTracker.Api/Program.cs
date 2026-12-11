using System.Diagnostics;
using EtlTracker.Core.Abstractions;
using EtlTracker.Core.Contracts;
using EtlTracker.Core.Telemetry;
using EtlTracker.Infrastructure;
using Microsoft.AspNetCore.Http.Timeouts;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();

var connectionString = builder.Configuration.GetConnectionString("TelemetryDb")
    ?? throw new InvalidOperationException("ConnectionStrings:TelemetryDb is not configured.");

var defaultTimeoutSeconds = builder.Configuration.GetValue("RequestTimeouts:DefaultSeconds", 10);
var healthTimeoutSeconds = builder.Configuration.GetValue("RequestTimeouts:HealthSeconds", 2);

builder.Services.AddEtlTrackerInfrastructure(connectionString);

builder.Services.AddRequestTimeouts(options =>
{
    options.DefaultPolicy = new RequestTimeoutPolicy
    {
        Timeout = TimeSpan.FromSeconds(defaultTimeoutSeconds),
        TimeoutStatusCode = StatusCodes.Status504GatewayTimeout
    };
});

builder.Services
    .AddOpenTelemetry()
    .WithTracing(tracing =>
    {
        tracing.AddSource(EtlTelemetry.SourceName);
    })
    .WithMetrics(metrics =>
    {
        metrics.AddMeter(EtlTelemetry.MeterName);
    });

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();
app.UseRequestTimeouts();

// Health
app.MapGet("/health", async (
    IEtlRunRepository runs,
    CancellationToken cancellationToken) =>
{
    try
    {
        _ = await runs.GetByIdAsync(Guid.Empty, cancellationToken);

        return Results.Ok(new
        {
            status = "Healthy",
            database = "Reachable"
        });
    }
    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
    {
        return Results.StatusCode(StatusCodes.Status499ClientClosedRequest);
    }
    catch (OperationCanceledException)
    {
        return Results.Json(new
        {
            status = "Unhealthy",
            database = "TimedOut",
            error = "Database health check timed out."
        }, statusCode: StatusCodes.Status503ServiceUnavailable);
    }
    catch (Exception ex)
    {
        return Results.Json(new
        {
            status = "Unhealthy",
            database = "Unreachable",
            error = ex.Message
        }, statusCode: StatusCodes.Status503ServiceUnavailable);
    }
}).WithRequestTimeout(TimeSpan.FromSeconds(healthTimeoutSeconds));

// Runs
app.MapPost("/api/runs", async (
    StartEtlRunCommand command,
    IEtlRunRepository runs,
    CancellationToken cancellationToken) =>
{
    using var activity = EtlTelemetry.StartRunActivity(
        command.PipelineName,
        command.SourceSystem,
        command.Environment);

    var effectiveCommand = string.IsNullOrWhiteSpace(command.TraceId) && activity is not null
        ? command with { TraceId = activity.TraceId.ToString() }
        : command;

    await runs.StartRunAsync(effectiveCommand, cancellationToken);

    EtlTelemetry.RunsStarted.Add(
        1,
        new TagList
        {
            { "etl.pipeline_name", effectiveCommand.PipelineName },
            { "deployment.environment", effectiveCommand.Environment ?? "unknown" }
        });

    return Results.Created($"/api/runs/{effectiveCommand.RunId}", new { effectiveCommand.RunId });
});

app.MapPost("/api/runs/{runId:guid}/complete", async (
    Guid runId,
    CompleteEtlRunCommand command,
    IEtlRunRepository runs,
    CancellationToken cancellationToken) =>
{
    var normalized = command.RunId == runId ? command : command with { RunId = runId };
    await runs.CompleteRunAsync(normalized, cancellationToken);

    var durationMs = (normalized.FinishedAt - DateTimeOffset.UtcNow).TotalMilliseconds;
    EtlTelemetry.RecordRunCompleted(
        pipelineName: normalized.RunId.ToString("D"),
        environment: null,
        status: normalized.FinalStatus,
        durationMs: Math.Max(0, durationMs));

    return Results.NoContent();
});

app.MapGet("/api/runs/{runId:guid}", async (
    Guid runId,
    IEtlRunRepository runs,
    CancellationToken cancellationToken) =>
{
    var run = await runs.GetByIdAsync(runId, cancellationToken);
    return run is null ? Results.NotFound() : Results.Ok(run);
});

// Stages
app.MapPost("/api/runs/{runId:guid}/stages", async (
    Guid runId,
    StartEtlStageCommand command,
    IEtlStageRepository stages,
    CancellationToken cancellationToken) =>
{
    var normalized = command.RunId == runId ? command : command with { RunId = runId };
    using var activity = EtlTelemetry.StartStageActivity(
        normalized.RunId,
        normalized.StageName,
        normalized.Attempt);

    await stages.StartStageAsync(normalized, cancellationToken);

    EtlTelemetry.StagesStarted.Add(
        1,
        new TagList
        {
            { "etl.stage_name", normalized.StageName },
            { "etl.attempt", normalized.Attempt }
        });

    return Results.Created($"/api/runs/{runId}/stages/{normalized.StageId}", new { normalized.StageId });
});

app.MapPost("/api/stages/{stageId:guid}/complete", async (
    Guid stageId,
    CompleteEtlStageCommand command,
    IEtlStageRepository stages,
    CancellationToken cancellationToken) =>
{
    var normalized = command.StageId == stageId ? command : command with { StageId = stageId };
    await stages.CompleteStageAsync(normalized, cancellationToken);

    EtlTelemetry.RecordStageCompleted(
        pipelineName: "unknown",
        stageName: normalized.StageId.ToString("D"),
        status: normalized.FinalStatus,
        durationMs: 0);

    return Results.NoContent();
});

app.MapGet("/api/runs/{runId:guid}/stages", async (
    Guid runId,
    IEtlStageRepository stages,
    CancellationToken cancellationToken) =>
{
    var items = await stages.GetByRunIdAsync(runId, cancellationToken);
    return Results.Ok(items);
});

// Errors & Quarantine
app.MapPost("/api/runs/{runId:guid}/errors", async (
    Guid runId,
    RecordEtlErrorCommand command,
    IEtlErrorRepository errors,
    CancellationToken cancellationToken) =>
{
    var normalized = command.RunId == runId ? command : command with { RunId = runId };
    await errors.AddErrorAsync(normalized, cancellationToken);

    EtlTelemetry.RecordError(
        pipelineName: runId.ToString("D"),
        severity: normalized.Severity,
        quarantine: normalized.Quarantine,
        truncated: normalized.Truncated);

    return Results.Accepted($"/api/runs/{runId}/errors");
});

app.MapPost("/api/runs/{runId:guid}/errors/batch", async (
    Guid runId,
    IReadOnlyList<RecordEtlErrorCommand> commands,
    IEtlErrorRepository errors,
    CancellationToken cancellationToken) =>
{
    var normalized = commands
        .Select(c => c.RunId == runId ? c : c with { RunId = runId })
        .ToList();

    await errors.AddErrorsBatchAsync(normalized, cancellationToken);

    foreach (var item in normalized)
    {
        EtlTelemetry.RecordError(
            pipelineName: runId.ToString("D"),
            severity: item.Severity,
            quarantine: item.Quarantine,
            truncated: item.Truncated);
    }

    return Results.Accepted($"/api/runs/{runId}/errors", new { count = normalized.Count });
});

app.MapGet("/api/runs/{runId:guid}/errors", async (
    Guid runId,
    bool? quarantineOnly,
    IEtlErrorRepository errors,
    CancellationToken cancellationToken) =>
{
    var items = await errors.GetByRunIdAsync(runId, quarantineOnly, cancellationToken);
    return Results.Ok(items);
});

app.Run();