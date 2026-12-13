using System.Collections.Concurrent;
using EtlTracker.Core.Abstractions;
using EtlTracker.Core.Contracts;
using EtlTracker.Core.Models;
using EtlTracker.Infrastructure.Buffering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace EtlTracker.Tests;

public sealed class BufferedErrorTrackerTests
{
    [Fact]
    public async Task Flush_ByBatchSize_WritesBatchToRepository()
    {
        var fakeRepo = new FakeErrorRepository();
        var services = new ServiceCollection();
        services.AddSingleton<IEtlErrorRepository>(fakeRepo);
        var provider = services.BuildServiceProvider();
        var scopeFactory = provider.GetRequiredService<IServiceScopeFactory>();

        var options = new BufferedErrorTrackerOptions
        {
            Capacity = 100,
            BatchSize = 3,
            FlushInterval = TimeSpan.FromSeconds(30),
            ShutdownDrainTimeout = TimeSpan.FromSeconds(5)
        };

        using var tracker = new BufferedErrorTracker(
            scopeFactory,
            options,
            NullLogger<BufferedErrorTracker>.Instance);

        using var cts = new CancellationTokenSource();
        await tracker.StartAsync(cts.Token);

        var runId = Guid.NewGuid();
        for (var i = 0; i < 3; i++)
        {
            await tracker.EnqueueAsync(CreateError(runId, $"SKU-{i}"), cts.Token);
        }

        await fakeRepo.WaitForBatchesAsync(expectedBatches: 1, TimeSpan.FromSeconds(5));

        await tracker.StopAsync(CancellationToken.None);

        Assert.Single(fakeRepo.Batches);
        Assert.Equal(3, fakeRepo.Batches[0].Count);
    }

    [Fact]
    public async Task Flush_ByInterval_WritesPartialBatchWithoutWaitingForFullSize()
    {
        var fakeRepo = new FakeErrorRepository();
        var services = new ServiceCollection();
        services.AddSingleton<IEtlErrorRepository>(fakeRepo);
        var provider = services.BuildServiceProvider();
        var scopeFactory = provider.GetRequiredService<IServiceScopeFactory>();

        var options = new BufferedErrorTrackerOptions
        {
            Capacity = 100,
            BatchSize = 50,
            FlushInterval = TimeSpan.FromMilliseconds(50),
            ShutdownDrainTimeout = TimeSpan.FromSeconds(5)
        };

        using var tracker = new BufferedErrorTracker(
            scopeFactory,
            options,
            NullLogger<BufferedErrorTracker>.Instance);

        using var cts = new CancellationTokenSource();
        await tracker.StartAsync(cts.Token);

        await tracker.EnqueueAsync(CreateError(Guid.NewGuid(), "SKU-1002"), cts.Token);

        await fakeRepo.WaitForBatchesAsync(expectedBatches: 1, TimeSpan.FromSeconds(5));

        await tracker.StopAsync(CancellationToken.None);

        Assert.Single(fakeRepo.Batches);
        Assert.Single(fakeRepo.Batches[0]);
    }

    [Fact]
    public async Task StopAsync_DrainsRemainingBufferedItems()
    {
        var fakeRepo = new FakeErrorRepository();
        var services = new ServiceCollection();
        services.AddSingleton<IEtlErrorRepository>(fakeRepo);
        var provider = services.BuildServiceProvider();
        var scopeFactory = provider.GetRequiredService<IServiceScopeFactory>();

        var options = new BufferedErrorTrackerOptions
        {
            Capacity = 100,
            BatchSize = 100,
            FlushInterval = TimeSpan.FromSeconds(60),
            ShutdownDrainTimeout = TimeSpan.FromSeconds(5)
        };

        using var tracker = new BufferedErrorTracker(
            scopeFactory,
            options,
            NullLogger<BufferedErrorTracker>.Instance);

        await tracker.StartAsync(CancellationToken.None);

        var runId = Guid.NewGuid();
        await tracker.EnqueueAsync(CreateError(runId, "SKU-A"), CancellationToken.None);
        await tracker.EnqueueAsync(CreateError(runId, "SKU-B"), CancellationToken.None);

        // Give the background worker a moment to pull items from the channel into its local batch before stopping
        await Task.Delay(50);
        await tracker.StopAsync(CancellationToken.None);

        var totalWritten = fakeRepo.Batches.Sum(b => b.Count);
        Assert.Equal(2, totalWritten);
    }

    private static RecordEtlErrorCommand CreateError(Guid runId, string recordKey) =>
        new(
            RunId: runId,
            StageId: null,
            OccurredAt: DateTimeOffset.UtcNow,
            Severity: "error",
            Quarantine: false,
            Truncated: false,
            ErrorCode: "E_TEST",
            ErrorMessage: "Test error",
            RecordKey: recordKey,
            PayloadJson: "{}",
            ContextJson: "{}");

    private sealed class FakeErrorRepository : IEtlErrorRepository
    {
        private readonly SemaphoreSlim _batchSignal = new(0);
        private readonly ConcurrentQueue<IReadOnlyList<RecordEtlErrorCommand>> _batches = new();

        public IReadOnlyList<IReadOnlyList<RecordEtlErrorCommand>> Batches => _batches.ToArray();

        public Task AddErrorAsync(RecordEtlErrorCommand command, CancellationToken cancellationToken = default)
        {
            _batches.Enqueue([command]);
            _batchSignal.Release();
            return Task.CompletedTask;
        }

        public Task AddErrorsBatchAsync(
            IEnumerable<RecordEtlErrorCommand> commands,
            CancellationToken cancellationToken = default)
        {
            var list = commands.ToList();
            if (list.Count > 0)
            {
                _batches.Enqueue(list);
                _batchSignal.Release();
            }

            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<EtlRunError>> GetByRunIdAsync(
            Guid runId,
            bool? quarantineOnly = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<EtlRunError>>([]);

        public async Task WaitForBatchesAsync(int expectedBatches, TimeSpan timeout)
        {
            using var cts = new CancellationTokenSource(timeout);
            for (var i = 0; i < expectedBatches; i++)
            {
                await _batchSignal.WaitAsync(cts.Token);
            }
        }
    }
}
