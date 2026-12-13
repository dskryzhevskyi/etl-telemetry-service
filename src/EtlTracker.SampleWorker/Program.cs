using EtlTracker.Core.Abstractions;
using EtlTracker.Core.Contracts;
using EtlTracker.Core.Domain;
using EtlTracker.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var builder = Host.CreateApplicationBuilder(args);

string connectionString = builder.Configuration["ConnectionStrings:TelemetryDb"]
    ?? "Host=localhost;Port=5432;Database=etl_telemetry_dev;Username=postgres;Password=postgres";

builder.Services.AddEtlTrackerInfrastructure(connectionString);

using var host = builder.Build();
using var scope = host.Services.CreateScope();

var runs = scope.ServiceProvider.GetRequiredService<IEtlRunRepository>();
var stages = scope.ServiceProvider.GetRequiredService<IEtlStageRepository>();
var errors = scope.ServiceProvider.GetRequiredService<IEtlErrorRepository>();

var runId = Guid.NewGuid();
var startedAt = DateTimeOffset.UtcNow;

long rowsRead = 0;
long rowsWritten = 0;
long rowsQuarantined = 0;
string finalStatus = EtlRunStatus.Succeeded;
var quarantineBuffer = new List<RecordEtlErrorCommand>();

await runs.StartRunAsync(new StartEtlRunCommand(
    RunId: runId,
    PipelineName: "catalog_import",
    SourceSystem: "vendor_feed",
    ToolName: "CatalogImporter",
    ToolVersion: "1.0.0",
    Environment: builder.Environment.EnvironmentName,
    StartedAt: startedAt,
    TraceId: Guid.NewGuid().ToString("N"),
    MetadataJson: """{"batch":"2026-12-08"}"""
));

try
{
    // 1. Extract stage with an internal retry (retry_count = 1)
    var extractStageId = Guid.NewGuid();
    var extractStart = DateTimeOffset.UtcNow;
    int extractRetries = 0;
    long extractIn = 0;
    long extractOut = 0;
    long extractSkipped = 0;

    await stages.StartStageAsync(new StartEtlStageCommand(
        StageId: extractStageId,
        RunId: runId,
        StageName: "extract",
        StageOrder: 10,
        Attempt: 1,
        RetryCount: 0,
        StartedAt: extractStart
    ));

    try
    {
        // Simulate a transient source failure and an internal retry within the stage
        extractRetries = 1;
        extractIn = 100;
        extractSkipped = 3;
        extractOut = 97;
        rowsRead = extractOut;

        // Route 2 malformed rows to quarantine without aborting the pipeline
        quarantineBuffer.Add(RecordEtlErrorCommand.QuarantineItem(
            RunId: runId,
            StageId: extractStageId,
            OccurredAt: DateTimeOffset.UtcNow,
            ErrorCode: "INVALID_PRICE",
            ErrorMessage: "Price cannot be negative or empty",
            RecordKey: "SKU-0042",
            PayloadJson: """{"sku":"SKU-0042","price":-5.00}""",
            ContextJson: """{"stage":"extract","line":42}"""
        ));

        quarantineBuffer.Add(RecordEtlErrorCommand.QuarantineItem(
            RunId: runId,
            StageId: extractStageId,
            OccurredAt: DateTimeOffset.UtcNow,
            ErrorCode: "MISSING_SKU",
            ErrorMessage: "Required SKU field is missing",
            RecordKey: "LINE-88",
            PayloadJson: """{"title":"Brake Pad Set","price":29.90}""",
            ContextJson: """{"stage":"extract","line":88}"""
        ));

        rowsQuarantined += quarantineBuffer.Count;
        await errors.AddErrorsBatchAsync(quarantineBuffer);
        quarantineBuffer.Clear();

        await stages.CompleteStageAsync(new CompleteEtlStageCommand(
            StageId: extractStageId,
            FinalStatus: EtlStageStatus.Succeeded,
            FinishedAt: DateTimeOffset.UtcNow,
            RetryCount: extractRetries,
            RowsIn: extractIn,
            RowsOut: extractOut,
            RowsFailed: rowsQuarantined,
            RowsSkipped: extractSkipped,
            MetricsJson: """{"source_latency_ms":145}"""
        ));
    }
    catch
    {
        await stages.CompleteStageAsync(new CompleteEtlStageCommand(
            StageId: extractStageId,
            FinalStatus: EtlStageStatus.Failed,
            FinishedAt: DateTimeOffset.UtcNow,
            RetryCount: extractRetries,
            RowsIn: extractIn,
            RowsOut: extractOut,
            RowsFailed: rowsQuarantined + 1,
            RowsSkipped: extractSkipped
        ));
        throw;
    }

    // 2. Load stage
    var loadStageId = Guid.NewGuid();
    var loadStart = DateTimeOffset.UtcNow;

    await stages.StartStageAsync(new StartEtlStageCommand(
        StageId: loadStageId,
        RunId: runId,
        StageName: "load",
        StageOrder: 20,
        Attempt: 1,
        RetryCount: 0,
        StartedAt: loadStart
    ));

    rowsWritten = extractOut - rowsQuarantined;

    await stages.CompleteStageAsync(new CompleteEtlStageCommand(
        StageId: loadStageId,
        FinalStatus: EtlStageStatus.Succeeded,
        FinishedAt: DateTimeOffset.UtcNow,
        RetryCount: 0,
        RowsIn: extractOut,
        RowsOut: rowsWritten,
        RowsFailed: 0,
        RowsSkipped: 0
    ));

    finalStatus = rowsQuarantined > 0 ? EtlRunStatus.Partial : EtlRunStatus.Succeeded;
}
catch (Exception ex)
{
    finalStatus = EtlRunStatus.Failed;

    await errors.AddErrorAsync(RecordEtlErrorCommand.SystemError(
        RunId: runId,
        StageId: null,
        OccurredAt: DateTimeOffset.UtcNow,
        ErrorCode: ex.GetType().Name,
        ErrorMessage: ex.Message,
        ContextJson: """{"phase":"pipeline_execution"}""",
        Severity: EtlErrorSeverity.Fatal
    ));
}
finally
{
    await runs.CompleteRunAsync(new CompleteEtlRunCommand(
        RunId: runId,
        FinalStatus: finalStatus,
        FinishedAt: DateTimeOffset.UtcNow,
        RowsRead: rowsRead,
        RowsWritten: rowsWritten,
        RowsQuarantined: rowsQuarantined
    ));
}
