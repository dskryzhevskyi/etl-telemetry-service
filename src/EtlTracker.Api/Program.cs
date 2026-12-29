using System.Diagnostics;
using EtlTracker.Core.Abstractions;
using EtlTracker.Core.Contracts;
using EtlTracker.Core.Telemetry;
using EtlTracker.Infrastructure;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http.Timeouts;
using Npgsql;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

const int maxErrorBatchSize = 1000;

var builder = WebApplication.CreateBuilder(args);

builder.Configuration.AddKeyPerFile("/run/secrets", optional: true);

builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();

var rawConnectionString = builder.Configuration.GetConnectionString("TelemetryDb");
if (string.IsNullOrWhiteSpace(rawConnectionString))
{
    throw new InvalidOperationException("ConnectionStrings:TelemetryDb is not configured.");
}

var csBuilder = new NpgsqlConnectionStringBuilder(rawConnectionString.Trim());

var dbPassword = builder.Configuration["Database:Password"]?.Trim();
if (!string.IsNullOrEmpty(dbPassword))
{
    csBuilder.Password = dbPassword;
}

var connectionString = csBuilder.ConnectionString;

var defaultTimeoutSeconds = builder.Configuration.GetValue("RequestTimeouts:DefaultSeconds", 10);
var healthTimeoutSeconds = builder.Configuration.GetValue("RequestTimeouts:HealthSeconds", 2);
var authEnabled = builder.Configuration.GetValue("Auth:Enabled", false);
var httpsRedirectionEnabled = builder.Configuration.GetValue("HttpsRedirection:Enabled", false);
var otlpEndpoint = builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"];

builder.Services.AddEtlTrackerInfrastructure(connectionString);

builder.Services.AddRequestTimeouts(options =>
{
    options.DefaultPolicy = new RequestTimeoutPolicy
    {
        Timeout = TimeSpan.FromSeconds(defaultTimeoutSeconds),
        TimeoutStatusCode = StatusCodes.Status504GatewayTimeout
    };
});

if (authEnabled)
{
    var authority = builder.Configuration["Auth:Authority"]
        ?? throw new InvalidOperationException("Auth:Authority is required when Auth:Enabled is true.");
    var audience = builder.Configuration["Auth:Audience"]
        ?? throw new InvalidOperationException("Auth:Audience is required when Auth:Enabled is true.");

    builder.Services
        .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
        .AddJwtBearer(options =>
        {
            options.Authority = authority;
            options.Audience = audience;
            options.RequireHttpsMetadata = builder.Configuration.GetValue("Auth:RequireHttpsMetadata", true);
        });

    builder.Services.AddAuthorization();
}

builder.Services
    .AddOpenTelemetry()
    .WithTracing(tracing =>
    {
        tracing
            .AddSource(EtlTelemetry.SourceName)
            .AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation()
            .AddNpgsql();

        if (!string.IsNullOrWhiteSpace(otlpEndpoint))
        {
            tracing.AddOtlpExporter();
        }
    })
    .WithMetrics(metrics =>
    {
        metrics
            .AddMeter(EtlTelemetry.MeterName)
            .AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation();

        if (!string.IsNullOrWhiteSpace(otlpEndpoint))
        {
            metrics.AddOtlpExporter();
        }
    });

var app = builder.Build();

app.UseExceptionHandler(exceptionApp =>
{
    exceptionApp.Run(async context =>
    {
        var exception = context.Features.Get<IExceptionHandlerFeature>()?.Error;

        var (statusCode, title) = exception switch
        {
            PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }
                => (StatusCodes.Status409Conflict, "Resource already exists."),
            PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation }
                => (StatusCodes.Status404NotFound, "Referenced parent resource was not found."),
            PostgresException { SqlState: PostgresErrorCodes.InvalidTextRepresentation }
                => (StatusCodes.Status400BadRequest, "Invalid input format."),
            ArgumentException
                => (StatusCodes.Status400BadRequest, exception.Message),
            _ => (StatusCodes.Status500InternalServerError, "An unexpected error occurred.")
        };

        await Results.Problem(title: title, statusCode: statusCode).ExecuteAsync(context);
    });
});

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

if (httpsRedirectionEnabled)
{
    app.UseHttpsRedirection();
}

app.UseRequestTimeouts();

if (authEnabled)
{
    app.UseAuthentication();
    app.UseAuthorization();
}

// Health (always anonymous)
app.MapGet("/health", async (
    NpgsqlDataSource dataSource,
    CancellationToken cancellationToken) =>
{
    try
    {
        await using var cmd = dataSource.CreateCommand("SELECT 1;");
        _ = await cmd.ExecuteScalarAsync(cancellationToken);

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

var api = app.MapGroup("/api");
if (authEnabled)
{
    api.RequireAuthorization();
}

// Runs
api.MapPost("/runs", async (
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

api.MapPost("/runs/{runId:guid}/complete", async (
    Guid runId,
    CompleteEtlRunCommand command,
    IEtlRunRepository runs,
    CancellationToken cancellationToken) =>
{
    var existing = await runs.GetByIdAsync(runId, cancellationToken);
    if (existing is null)
    {
        return Results.NotFound();
    }

    var normalized = command.RunId == runId ? command : command with { RunId = runId };
    await runs.CompleteRunAsync(normalized, cancellationToken);

    var durationMs = Math.Max(0, (normalized.FinishedAt - existing.StartedAt).TotalMilliseconds);
    EtlTelemetry.RecordRunCompleted(
        pipelineName: existing.PipelineName,
        environment: existing.Environment,
        status: normalized.FinalStatus,
        durationMs: durationMs);

    return Results.NoContent();
});

api.MapGet("/runs/{runId:guid}", async (
    Guid runId,
    IEtlRunRepository runs,
    CancellationToken cancellationToken) =>
{
    var run = await runs.GetByIdAsync(runId, cancellationToken);
    return run is null ? Results.NotFound() : Results.Ok(run);
});

// Stages
api.MapPost("/runs/{runId:guid}/stages", async (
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

api.MapPost("/stages/{stageId:guid}/complete", async (
    Guid stageId,
    CompleteEtlStageCommand command,
    IEtlStageRepository stages,
    IEtlRunRepository runs,
    CancellationToken cancellationToken) =>
{
    var existingStage = await stages.GetByIdAsync(stageId, cancellationToken);
    if (existingStage is null)
    {
        return Results.NotFound();
    }

    var normalized = command.StageId == stageId ? command : command with { StageId = stageId };
    await stages.CompleteStageAsync(normalized, cancellationToken);

    var run = await runs.GetByIdAsync(existingStage.RunId, cancellationToken);
    var durationMs = Math.Max(0, (normalized.FinishedAt - existingStage.StartedAt).TotalMilliseconds);

    EtlTelemetry.RecordStageCompleted(
        pipelineName: run?.PipelineName ?? "unknown",
        stageName: existingStage.StageName,
        status: normalized.FinalStatus,
        durationMs: durationMs);

    return Results.NoContent();
});

api.MapGet("/runs/{runId:guid}/stages", async (
    Guid runId,
    IEtlStageRepository stages,
    CancellationToken cancellationToken) =>
{
    var items = await stages.GetByRunIdAsync(runId, cancellationToken);
    return Results.Ok(items);
});

// Errors & Quarantine
api.MapPost("/runs/{runId:guid}/errors", async (
    Guid runId,
    RecordEtlErrorCommand command,
    IEtlErrorRepository errors,
    IEtlRunRepository runs,
    CancellationToken cancellationToken) =>
{
    var normalized = command.RunId == runId ? command : command with { RunId = runId };
    await errors.AddErrorAsync(normalized, cancellationToken);

    var run = await runs.GetByIdAsync(runId, cancellationToken);

    EtlTelemetry.RecordError(
        pipelineName: run?.PipelineName ?? "unknown",
        severity: normalized.Severity,
        quarantine: normalized.Quarantine,
        truncated: normalized.Truncated);

    return Results.Accepted($"/api/runs/{runId}/errors");
});

api.MapPost("/runs/{runId:guid}/errors/batch", async (
    Guid runId,
    IReadOnlyList<RecordEtlErrorCommand> commands,
    IEtlErrorRepository errors,
    IEtlRunRepository runs,
    CancellationToken cancellationToken) =>
{
    if (commands.Count > maxErrorBatchSize)
    {
        return Results.Problem(
            title: "Batch size limit exceeded.",
            detail: $"A maximum of {maxErrorBatchSize} error records per batch is allowed.",
            statusCode: StatusCodes.Status400BadRequest);
    }

    var normalized = commands
        .Select(c => c.RunId == runId ? c : c with { RunId = runId })
        .ToList();

    await errors.AddErrorsBatchAsync(normalized, cancellationToken);

    if (normalized.Count > 0)
    {
        var run = await runs.GetByIdAsync(runId, cancellationToken);
        var pipelineName = run?.PipelineName ?? "unknown";

        foreach (var item in normalized)
        {
            EtlTelemetry.RecordError(
                pipelineName: pipelineName,
                severity: item.Severity,
                quarantine: item.Quarantine,
                truncated: item.Truncated);
        }
    }

    return Results.Accepted($"/api/runs/{runId}/errors", new { count = normalized.Count });
});

api.MapGet("/runs/{runId:guid}/errors", async (
    Guid runId,
    bool? quarantineOnly,
    IEtlErrorRepository errors,
    CancellationToken cancellationToken) =>
{
    var items = await errors.GetByRunIdAsync(runId, quarantineOnly, cancellationToken);
    return Results.Ok(items);
});

app.Run();