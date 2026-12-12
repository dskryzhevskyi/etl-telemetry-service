using System.Diagnostics;
using System.Diagnostics.Metrics;
using EtlTracker.Core.Contracts;
using EtlTracker.Core.Domain;
using EtlTracker.Core.Telemetry;

namespace EtlTracker.Tests;

public sealed class RecordEtlErrorCommandTests
{
    [Fact]
    public void QuarantineItem_SetsQuarantineFlagAndPreservesFields()
    {
        var runId = Guid.NewGuid();
        var stageId = Guid.NewGuid();
        var occurredAt = DateTimeOffset.UtcNow;

        var cmd = RecordEtlErrorCommand.QuarantineItem(
            RunId: runId,
            StageId: stageId,
            OccurredAt: occurredAt,
            ErrorCode: "INVALID_PRICE",
            ErrorMessage: "Negative price",
            RecordKey: "SKU-100",
            PayloadJson: "{\"price\":-5}",
            ContextJson: "{\"line\":42}",
            Truncated: true,
            Severity: EtlErrorSeverity.Warning);

        Assert.Equal(runId, cmd.RunId);
        Assert.Equal(stageId, cmd.StageId);
        Assert.Equal(occurredAt, cmd.OccurredAt);
        Assert.True(cmd.Quarantine);
        Assert.True(cmd.Truncated);
        Assert.Equal("INVALID_PRICE", cmd.ErrorCode);
        Assert.Equal("Negative price", cmd.ErrorMessage);
        Assert.Equal("SKU-100", cmd.RecordKey);
        Assert.Equal("{\"price\":-5}", cmd.PayloadJson);
        Assert.Equal("{\"line\":42}", cmd.ContextJson);
        Assert.Equal(EtlErrorSeverity.Warning, cmd.Severity);
    }

    [Fact]
    public void QuarantineItem_UsesDefaultValuesWhenOptionalArgumentsOmitted()
    {
        var runId = Guid.NewGuid();
        var occurredAt = DateTimeOffset.UtcNow;

        var cmd = RecordEtlErrorCommand.QuarantineItem(
            RunId: runId,
            StageId: null,
            OccurredAt: occurredAt,
            ErrorCode: "MISSING_SKU",
            ErrorMessage: "Missing SKU field",
            RecordKey: "ROW-7");

        Assert.Equal(runId, cmd.RunId);
        Assert.Null(cmd.StageId);
        Assert.True(cmd.Quarantine);
        Assert.False(cmd.Truncated);
        Assert.Equal("{}", cmd.PayloadJson);
        Assert.Equal("{}", cmd.ContextJson);
        Assert.Equal(EtlErrorSeverity.Error, cmd.Severity);
    }

    [Fact]
    public void SystemError_ResetsQuarantineTruncatedAndRecordKey()
    {
        var runId = Guid.NewGuid();
        var occurredAt = DateTimeOffset.UtcNow;

        var cmd = RecordEtlErrorCommand.SystemError(
            RunId: runId,
            StageId: null,
            OccurredAt: occurredAt,
            ErrorCode: "DB_TIMEOUT",
            ErrorMessage: "Connection timed out",
            ContextJson: "{\"host\":\"pg\"}",
            Severity: EtlErrorSeverity.Fatal);

        Assert.Equal(runId, cmd.RunId);
        Assert.Null(cmd.StageId);
        Assert.False(cmd.Quarantine);
        Assert.False(cmd.Truncated);
        Assert.Null(cmd.RecordKey);
        Assert.Equal("{}", cmd.PayloadJson);
        Assert.Equal("{\"host\":\"pg\"}", cmd.ContextJson);
        Assert.Equal(EtlErrorSeverity.Fatal, cmd.Severity);
    }
}

public sealed class EtlTelemetryTests
{
    [Fact]
    public void StartRunActivity_WhenListenerSubscribed_SetsExpectedTagsAndSkipsBlankOptionalTags()
    {
        Activity? captured = null;
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == EtlTelemetry.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStarted = activity => captured = activity
        };
        ActivitySource.AddActivityListener(listener);

        using var activity = EtlTelemetry.StartRunActivity("catalog_import", "Keystone", "  ");

        Assert.NotNull(activity);
        Assert.Same(activity, captured);
        Assert.Equal("etl.run", activity.DisplayName);
        Assert.Equal("catalog_import", activity.GetTagItem("etl.pipeline_name"));
        Assert.Equal("Keystone", activity.GetTagItem("etl.source_system"));
        Assert.Null(activity.GetTagItem("deployment.environment"));
    }

    [Fact]
    public void RecordRunCompleted_EmitsCounterAndHistogramMeasurement()
    {
        long counterSum = 0;
        double recordedDuration = 0;

        using var meterListener = new MeterListener
        {
            InstrumentPublished = (instrument, listener) =>
            {
                if (instrument.Meter.Name == EtlTelemetry.MeterName)
                {
                    listener.EnableMeasurementEvents(instrument);
                }
            }
        };

        meterListener.SetMeasurementEventCallback<long>((instrument, measurement, _, _) =>
        {
            if (instrument.Name == "etl.runs.completed")
            {
                counterSum += measurement;
            }
        });

        meterListener.SetMeasurementEventCallback<double>((instrument, measurement, _, _) =>
        {
            if (instrument.Name == "etl.run.duration")
            {
                recordedDuration = measurement;
            }
        });

        meterListener.Start();

        EtlTelemetry.RecordRunCompleted("catalog_import", "prod", EtlRunStatus.Succeeded, 125.5);
        meterListener.RecordObservableInstruments();

        Assert.Equal(1, counterSum);
        Assert.Equal(125.5, recordedDuration);
    }
}