using EtlTracker.Core.Abstractions;
using EtlTracker.Core.Contracts;
using EtlTracker.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();

var connectionString = builder.Configuration.GetConnectionString("TelemetryDb")
    ?? throw new InvalidOperationException("ConnectionStrings:TelemetryDb is not configured.");

builder.Services.AddEtlTrackerInfrastructure(connectionString);

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

// Runs
app.MapPost("/api/runs", async (
    StartEtlRunCommand command,
    IEtlRunRepository runs,
    CancellationToken cancellationToken) =>
{
    await runs.StartRunAsync(command, cancellationToken);
    return Results.Created($"/api/runs/{command.RunId}", new { command.RunId });
});

app.MapPost("/api/runs/{runId:guid}/complete", async (
    Guid runId,
    CompleteEtlRunCommand command,
    IEtlRunRepository runs,
    CancellationToken cancellationToken) =>
{
    var normalized = command.RunId == runId ? command : command with { RunId = runId };
    await runs.CompleteRunAsync(normalized, cancellationToken);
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
    await stages.StartStageAsync(normalized, cancellationToken);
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