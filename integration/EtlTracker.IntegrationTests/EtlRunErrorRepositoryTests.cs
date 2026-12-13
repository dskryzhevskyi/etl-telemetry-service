using System.Text;
using EtlTracker.Core.Abstractions;
using EtlTracker.Core.Contracts;
using EtlTracker.Core.Domain;
using EtlTracker.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace EtlTracker.IntegrationTests.Repositories;

[Collection(nameof(PostgresCollection))]
public sealed class EtlRunErrorRepositoryTests(PostgresTestFixture fixture)
{
    [Fact]
    public async Task AddErrorAndBatch_FiltersByQuarantine_AndOrdersDescending()
    {
        var runId = Guid.NewGuid();
        var stageId = Guid.NewGuid();
        var baseTime = DateTimeOffset.UtcNow.AddMinutes(-2);

        try
        {
            await using var scope = fixture.CreateScope();
            var runRepo = scope.ServiceProvider.GetRequiredService<IEtlRunRepository>();
            var stageRepo = scope.ServiceProvider.GetRequiredService<IEtlStageRepository>();
            var errorRepo = scope.ServiceProvider.GetRequiredService<IEtlErrorRepository>();

            await runRepo.StartRunAsync(new StartEtlRunCommand(
                RunId: runId,
                PipelineName: "integration_errors_pipeline",
                SourceSystem: "test_feed",
                ToolName: "IntegrationRunner",
                ToolVersion: "0.1.0",
                Environment: "test",
                StartedAt: baseTime.AddSeconds(-10)
            ));

            await stageRepo.StartStageAsync(new StartEtlStageCommand(
                StageId: stageId,
                RunId: runId,
                StageName: "parse",
                StageOrder: 10,
                Attempt: 1,
                RetryCount: 0,
                StartedAt: baseTime.AddSeconds(-5)
            ));

            // Empty batch should be a no-op
            await errorRepo.AddErrorsBatchAsync([]);

            // Single system error (quarantine = false, stageId = null)
            await errorRepo.AddErrorAsync(RecordEtlErrorCommand.SystemError(
                RunId: runId,
                StageId: null,
                OccurredAt: baseTime,
                ErrorCode: "HTTP_503",
                ErrorMessage: "Upstream catalog unavailable",
                ContextJson: """{"attempt":1}""",
                Severity: EtlErrorSeverity.Error
            ));

            // Batch of quarantined records via PostgreSQL binary COPY
            await errorRepo.AddErrorsBatchAsync([
                RecordEtlErrorCommand.QuarantineItem(
                    RunId: runId,
                    StageId: stageId,
                    OccurredAt: baseTime.AddSeconds(1),
                    ErrorCode: "INVALID_PRICE",
                    ErrorMessage: "Negative price",
                    RecordKey: "SKU-1",
                    PayloadJson: """{"sku":"SKU-1","price":-10}"""
                ),
                RecordEtlErrorCommand.QuarantineItem(
                    RunId: runId,
                    StageId: stageId,
                    OccurredAt: baseTime.AddSeconds(2),
                    ErrorCode: null,
                    ErrorMessage: "Missing required attribute",
                    RecordKey: "  SKU-2  ",
                    PayloadJson: """{"sku":"SKU-2"}"""
                )
            ]);

            var allErrors = await errorRepo.GetByRunIdAsync(runId, quarantineOnly: null);
            Assert.Equal(3, allErrors.Count);
            Assert.Equal("Missing required attribute", allErrors[0].ErrorMessage);
            Assert.Equal("SKU-2", allErrors[0].RecordKey);
            Assert.Null(allErrors[0].ErrorCode);
            Assert.Equal("INVALID_PRICE", allErrors[1].ErrorCode);
            Assert.Equal("HTTP_503", allErrors[2].ErrorCode);
            Assert.Null(allErrors[2].StageId);

            var quarantinedOnly = await errorRepo.GetByRunIdAsync(runId, quarantineOnly: true);
            Assert.Equal(2, quarantinedOnly.Count);
            Assert.All(quarantinedOnly, e => Assert.True(e.Quarantine));

            var nonQuarantinedOnly = await errorRepo.GetByRunIdAsync(runId, quarantineOnly: false);
            Assert.Single(nonQuarantinedOnly);
            Assert.False(nonQuarantinedOnly[0].Quarantine);
            Assert.Equal("HTTP_503", nonQuarantinedOnly[0].ErrorCode);
        }
        finally
        {
            await fixture.DeleteRunAsync(runId);
        }
    }

    [Fact]
    public async Task AddErrorAsync_LargePayloadWithMultibyteChars_TruncatesSafelyIntoJsonb()
    {
        var runId = Guid.NewGuid();
        var oversizedText = string.Concat(Enumerable.Repeat("Multibyte UTF-8 truncation test — café 🚀 ", 2_000));
        var oversizedPayload = $$"""{"raw":"{{oversizedText}}"}""";
        Assert.True(Encoding.UTF8.GetByteCount(oversizedPayload) > PayloadTruncator.DefaultMaxBytes);

        try
        {
            await using var scope = fixture.CreateScope();
            var runRepo = scope.ServiceProvider.GetRequiredService<IEtlRunRepository>();
            var errorRepo = scope.ServiceProvider.GetRequiredService<IEtlErrorRepository>();

            await runRepo.StartRunAsync(new StartEtlRunCommand(
                RunId: runId,
                PipelineName: "integration_truncation_pipeline",
                SourceSystem: "test_feed",
                ToolName: "IntegrationRunner",
                ToolVersion: "0.1.0",
                Environment: "test",
                StartedAt: DateTimeOffset.UtcNow.AddSeconds(-5)
            ));

            await errorRepo.AddErrorAsync(new RecordEtlErrorCommand(
                RunId: runId,
                StageId: null,
                OccurredAt: DateTimeOffset.UtcNow,
                Severity: EtlErrorSeverity.Warning,
                Quarantine: true,
                Truncated: false,
                ErrorCode: "OVERSIZED_PAYLOAD",
                ErrorMessage: "Payload exceeded byte budget",
                RecordKey: "KEY-BIG-1",
                PayloadJson: oversizedPayload
            ));

            var stored = Assert.Single(await errorRepo.GetByRunIdAsync(runId));
            Assert.True(stored.Truncated);
            Assert.Contains("_truncated", stored.PayloadJson);
            Assert.True(Encoding.UTF8.GetByteCount(stored.PayloadJson) <= PayloadTruncator.DefaultMaxBytes);
        }
        finally
        {
            await fixture.DeleteRunAsync(runId);
        }
    }
}
