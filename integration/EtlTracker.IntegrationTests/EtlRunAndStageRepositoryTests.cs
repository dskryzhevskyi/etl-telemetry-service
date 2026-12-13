using EtlTracker.Core.Abstractions;
using EtlTracker.Core.Contracts;
using EtlTracker.Core.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace EtlTracker.IntegrationTests.Repositories;

[CollectionDefinition(nameof(PostgresCollection))]
public sealed class PostgresCollection : ICollectionFixture<PostgresTestFixture>;

[Collection(nameof(PostgresCollection))]
public sealed class EtlRunAndStageRepositoryTests(PostgresTestFixture fixture)
{
    [Fact]
    public async Task RunLifecycle_StartCompleteAndGetById_PersistsMetricsAndPreservesMetadataWhenNull()
    {
        var runId = Guid.NewGuid();
        var startedAt = DateTimeOffset.UtcNow.AddSeconds(-5);
        var finishedAt = DateTimeOffset.UtcNow;

        try
        {
            await using var scope = fixture.CreateScope();
            var runRepo = scope.ServiceProvider.GetRequiredService<IEtlRunRepository>();

            await runRepo.StartRunAsync(new StartEtlRunCommand(
                RunId: runId,
                PipelineName: "integration_catalog_import",
                SourceSystem: "test_vendor",
                ToolName: "IntegrationRunner",
                ToolVersion: "0.1.0",
                Environment: "test",
                StartedAt: startedAt,
                TraceId: "4bf92f3577b34da6a3ce929d0e0e4736",
                MetadataJson: """{"batch":"it-01"}"""
            ));

            var started = await runRepo.GetByIdAsync(runId);
            Assert.NotNull(started);
            Assert.Equal(EtlRunStatus.Running, started.Status);
            Assert.Null(started.FinishedAt);
            Assert.Null(started.DurationMs);
            Assert.Contains("it-01", started.MetadataJson);

            // MetadataJson == null must preserve existing metadata in the database
            await runRepo.CompleteRunAsync(new CompleteEtlRunCommand(
                RunId: runId,
                FinalStatus: EtlRunStatus.Partial,
                FinishedAt: finishedAt,
                RowsRead: 150,
                RowsWritten: 140,
                RowsQuarantined: 10,
                MetadataJson: null
            ));

            var completed = await runRepo.GetByIdAsync(runId);
            Assert.NotNull(completed);
            Assert.Equal(EtlRunStatus.Partial, completed.Status);
            Assert.NotNull(completed.FinishedAt);
            Assert.NotNull(completed.DurationMs);
            Assert.True(completed.DurationMs >= 0);
            Assert.Equal(150, completed.RowsRead);
            Assert.Equal(140, completed.RowsWritten);
            Assert.Equal(10, completed.RowsQuarantined);
            Assert.Contains("it-01", completed.MetadataJson);
        }
        finally
        {
            await fixture.DeleteRunAsync(runId);
        }
    }

    [Fact]
    public async Task Stages_StartCompleteAndGetByRunId_ReturnsOrderedByOrderAndAttempt()
    {
        var runId = Guid.NewGuid();
        var stageLoadId = Guid.NewGuid();
        var stageExtractAttempt2Id = Guid.NewGuid();
        var stageExtractAttempt1Id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        try
        {
            await using var scope = fixture.CreateScope();
            var runRepo = scope.ServiceProvider.GetRequiredService<IEtlRunRepository>();
            var stageRepo = scope.ServiceProvider.GetRequiredService<IEtlStageRepository>();

            await runRepo.StartRunAsync(new StartEtlRunCommand(
                RunId: runId,
                PipelineName: "integration_stages_check",
                SourceSystem: "test_vendor",
                ToolName: "IntegrationRunner",
                ToolVersion: "0.1.0",
                Environment: "test",
                StartedAt: now.AddMinutes(-1)
            ));

            // Insert intentionally out of order to verify ORDER BY stage_order, attempt, started_at
            await stageRepo.StartStageAsync(new StartEtlStageCommand(
                StageId: stageLoadId,
                RunId: runId,
                StageName: "load",
                StageOrder: 20,
                Attempt: 1,
                RetryCount: 0,
                StartedAt: now.AddSeconds(-10)
            ));

            await stageRepo.StartStageAsync(new StartEtlStageCommand(
                StageId: stageExtractAttempt2Id,
                RunId: runId,
                StageName: "extract",
                StageOrder: 10,
                Attempt: 2,
                RetryCount: 1,
                StartedAt: now.AddSeconds(-20)
            ));

            await stageRepo.StartStageAsync(new StartEtlStageCommand(
                StageId: stageExtractAttempt1Id,
                RunId: runId,
                StageName: "extract",
                StageOrder: 10,
                Attempt: 1,
                RetryCount: 0,
                StartedAt: now.AddSeconds(-30)
            ));

            await stageRepo.CompleteStageAsync(new CompleteEtlStageCommand(
                StageId: stageExtractAttempt2Id,
                FinalStatus: EtlStageStatus.Succeeded,
                FinishedAt: now.AddSeconds(-15),
                RetryCount: 2,
                RowsIn: 100,
                RowsOut: 95,
                RowsFailed: 3,
                RowsSkipped: 2,
                MetricsJson: """{"page_size":50}"""
            ));

            var stages = await stageRepo.GetByRunIdAsync(runId);
            Assert.Collection(
                stages,
                s =>
                {
                    Assert.Equal(stageExtractAttempt1Id, s.StageId);
                    Assert.Equal(1, s.Attempt);
                },
                s =>
                {
                    Assert.Equal(stageExtractAttempt2Id, s.StageId);
                    Assert.Equal(2, s.Attempt);
                    Assert.Equal(EtlStageStatus.Succeeded, s.Status);
                    Assert.Equal(2, s.RetryCount);
                    Assert.Equal(95, s.RowsOut);
                    Assert.Contains("page_size", s.MetricsJson);
                },
                s =>
                {
                    Assert.Equal(stageLoadId, s.StageId);
                    Assert.Equal(20, s.StageOrder);
                }
            );
        }
        finally
        {
            await fixture.DeleteRunAsync(runId);
        }
    }
}
