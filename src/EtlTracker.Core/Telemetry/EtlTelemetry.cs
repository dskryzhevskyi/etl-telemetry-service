using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace EtlTracker.Core.Telemetry;

/// <summary>
/// Central telemetry primitives (<see cref="ActivitySource"/> and <see cref="Meter"/>) for ETL tracking.
/// </summary>
public static class EtlTelemetry
{
    public const string SourceName = "EtlTracker.Core";
    public const string MeterName = "EtlTracker.Core";
    public const string Version = "1.0.0";

    public static readonly ActivitySource ActivitySource = new(SourceName, Version);
    public static readonly Meter Meter = new(MeterName, Version);

    public static readonly Counter<long> RunsStarted =
        Meter.CreateCounter<long>(
            "etl.runs.started",
            unit: "{run}",
            description: "Number of started ETL runs.");

    public static readonly Counter<long> RunsCompleted =
        Meter.CreateCounter<long>(
            "etl.runs.completed",
            unit: "{run}",
            description: "Number of completed ETL runs.");

    public static readonly Histogram<double> RunDurationMs =
        Meter.CreateHistogram<double>(
            "etl.run.duration",
            unit: "ms",
            description: "ETL run duration in milliseconds.");

    public static readonly Counter<long> StagesStarted =
        Meter.CreateCounter<long>(
            "etl.stages.started",
            unit: "{stage}",
            description: "Number of started ETL stages.");

    public static readonly Counter<long> StagesCompleted =
        Meter.CreateCounter<long>(
            "etl.stages.completed",
            unit: "{stage}",
            description: "Number of completed ETL stages.");

    public static readonly Histogram<double> StageDurationMs =
        Meter.CreateHistogram<double>(
            "etl.stage.duration",
            unit: "ms",
            description: "ETL stage duration in milliseconds.");

    public static readonly Counter<long> ErrorsRecorded =
        Meter.CreateCounter<long>(
            "etl.errors.recorded",
            unit: "{error}",
            description: "Number of recorded ETL errors and quarantined rows.");

    public static Activity? StartRunActivity(string pipelineName, string? sourceSystem, string? environment)
    {
        var activity = ActivitySource.StartActivity("etl.run", ActivityKind.Internal);
        if (activity is null)
        {
            return null;
        }

        activity.SetTag("etl.pipeline_name", pipelineName);
        if (!string.IsNullOrWhiteSpace(sourceSystem))
        {
            activity.SetTag("etl.source_system", sourceSystem);
        }

        if (!string.IsNullOrWhiteSpace(environment))
        {
            activity.SetTag("deployment.environment", environment);
        }

        return activity;
    }

    public static Activity? StartStageActivity(Guid runId, string stageName, int attempt)
    {
        var activity = ActivitySource.StartActivity("etl.stage", ActivityKind.Internal);
        if (activity is null)
        {
            return null;
        }

        activity.SetTag("etl.run_id", runId.ToString("D"));
        activity.SetTag("etl.stage_name", stageName);
        activity.SetTag("etl.attempt", attempt);

        return activity;
    }

    public static void RecordRunCompleted(
        string pipelineName,
        string? environment,
        string status,
        double durationMs)
    {
        var tags = new TagList
        {
            { "etl.pipeline_name", pipelineName },
            { "etl.status", status }
        };

        if (!string.IsNullOrWhiteSpace(environment))
        {
            tags.Add("deployment.environment", environment);
        }

        RunsCompleted.Add(1, tags);
        RunDurationMs.Record(durationMs, tags);
    }

    public static void RecordStageCompleted(
        string pipelineName,
        string stageName,
        string status,
        double durationMs)
    {
        var tags = new TagList
        {
            { "etl.pipeline_name", pipelineName },
            { "etl.stage_name", stageName },
            { "etl.status", status }
        };

        StagesCompleted.Add(1, tags);
        StageDurationMs.Record(durationMs, tags);
    }

    public static void RecordError(
        string pipelineName,
        string severity,
        bool quarantine,
        bool truncated)
    {
        var tags = new TagList
        {
            { "etl.pipeline_name", pipelineName },
            { "etl.severity", severity },
            { "etl.quarantine", quarantine },
            { "etl.truncated", truncated }
        };

        ErrorsRecorded.Add(1, tags);
    }
}