using EtlTracker.Core.Abstractions;
using EtlTracker.Core.Contracts;
using EtlTracker.Core.Domain;
using EtlTracker.Infrastructure;
using EtlTracker.Infrastructure.Buffering;
using EtlTracker.IntegrationTests.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace EtlTracker.IntegrationTests.Buffering;

[Collection(nameof(PostgresCollection))]
public sealed class BufferedErrorTrackerTests(PostgresTestFixture fixture)
{
    [Fact]
    public async Task StartAndStopHost_DrainsBufferedErrorsToDatabase()
    {
        var runId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddEtlTrackerInfrastructure(fixture.ConnectionString);
        builder.Services.AddSingleton(new BufferedErrorTrackerOptions
        {
            Capacity = 100,
            BatchSize = 50,
            FlushInterval = TimeSpan.FromSeconds(10),
            ShutdownDrainTimeout = TimeSpan.FromSeconds(5)
        });

        using var host = builder.Build();

        try
        {
            await using (var setupScope = host.Services.CreateAsyncScope())
            {
                var runRepo = setupScope.ServiceProvider.GetRequiredService<IEtlRunRepository>();
                await runRepo.StartRunAsync(new StartEtlRunCommand(
                    RunId: runId,
                    PipelineName: "integration_buffered_tracker",
                    SourceSystem: "test_feed",
                    ToolName: "IntegrationRunner",
                    ToolVersion: "0.1.0",
                    Environment: "test",
                    StartedAt: now.AddSeconds(-5)
                ));
            }

            await host.StartAsync();

            var tracker = host.Services.GetRequiredService<IBufferedErrorTracker>();

            for (var i = 0; i < 3; i++)
            {
                await tracker.EnqueueAsync(RecordEtlErrorCommand.QuarantineItem(
                    RunId: runId,
                    StageId: null,
                    OccurredAt: now.AddMilliseconds(i),
                    ErrorCode: "BAD_ROW",
                    ErrorMessage: $"Buffered error #{i}",
                    RecordKey: $"REC-{i}",
                    PayloadJson: $$"""{"index":{{i}}}""",
                    Severity: EtlErrorSeverity.Warning
                ));
            }

            await host.StopAsync();

            await using var verifyScope = host.Services.CreateAsyncScope();
            var errorRepo = verifyScope.ServiceProvider.GetRequiredService<IEtlErrorRepository>();
            var persisted = await errorRepo.GetByRunIdAsync(runId);

            Assert.Equal(3, persisted.Count);
            Assert.All(persisted, e => Assert.Equal("BAD_ROW", e.ErrorCode));
        }
        finally
        {
            await fixture.DeleteRunAsync(runId);
        }
    }
}