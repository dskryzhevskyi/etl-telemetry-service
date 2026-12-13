using System.Threading.Channels;
using EtlTracker.Core.Abstractions;
using EtlTracker.Core.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EtlTracker.Infrastructure.Buffering;

public sealed class BufferedErrorTrackerOptions
{
    public int Capacity { get; init; } = 10_000;
    public int BatchSize { get; init; } = 250;
    public TimeSpan FlushInterval { get; init; } = TimeSpan.FromMilliseconds(300);
    public TimeSpan ShutdownDrainTimeout { get; init; } = TimeSpan.FromSeconds(5);
}

public interface IBufferedErrorTracker
{
    ValueTask EnqueueAsync(RecordEtlErrorCommand command, CancellationToken cancellationToken = default);
    bool TryEnqueue(RecordEtlErrorCommand command);
}

public sealed class BufferedErrorTracker : BackgroundService, IBufferedErrorTracker
{
    private readonly Channel<RecordEtlErrorCommand> _channel;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly BufferedErrorTrackerOptions _options;
    private readonly ILogger<BufferedErrorTracker> _logger;

    public BufferedErrorTracker(
        IServiceScopeFactory scopeFactory,
        BufferedErrorTrackerOptions options,
        ILogger<BufferedErrorTracker> logger)
    {
        ArgumentNullException.ThrowIfNull(scopeFactory);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(logger);

        if (options.Capacity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options.Capacity), "Capacity must be greater than zero.");
        }

        if (options.BatchSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options.BatchSize), "BatchSize must be greater than zero.");
        }

        _scopeFactory = scopeFactory;
        _options = options;
        _logger = logger;

        var channelOptions = new BoundedChannelOptions(options.Capacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false
        };

        _channel = Channel.CreateBounded<RecordEtlErrorCommand>(channelOptions);
    }

    public ValueTask EnqueueAsync(RecordEtlErrorCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        return _channel.Writer.WriteAsync(command, cancellationToken);
    }

    public bool TryEnqueue(RecordEtlErrorCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        return _channel.Writer.TryWrite(command);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var batch = new List<RecordEtlErrorCommand>(_options.BatchSize);
        using var flushTimer = new PeriodicTimer(_options.FlushInterval);
        Task<bool>? timerTask = null;

        try
        {
            while (true)
            {
                while (batch.Count < _options.BatchSize && _channel.Reader.TryRead(out var item))
                {
                    batch.Add(item);
                }

                if (batch.Count >= _options.BatchSize)
                {
                    await FlushBatchAsync(batch, stoppingToken);
                    continue;
                }

                var waitToReadTask = _channel.Reader.WaitToReadAsync(stoppingToken).AsTask();
                timerTask ??= flushTimer.WaitForNextTickAsync(stoppingToken).AsTask();

                var completed = await Task.WhenAny(waitToReadTask, timerTask);

                if (completed == waitToReadTask)
                {
                    var hasMore = await waitToReadTask;
                    if (!hasMore)
                    {
                        break;
                    }
                }
                else
                {
                    var tick = await timerTask;
                    timerTask = null;

                    if (tick && batch.Count > 0)
                    {
                        await FlushBatchAsync(batch, stoppingToken);
                    }
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Graceful host shutdown: drain remaining buffered records below.
        }
        finally
        {
            if (timerTask is not null)
            {
                _ = timerTask.ContinueWith(
                    static t => _ = t.Exception,
                    CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
            }

            _channel.Writer.TryComplete();
            await DrainRemainingAsync(batch);
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        _channel.Writer.TryComplete();
        await base.StopAsync(cancellationToken);
    }

    private async Task DrainRemainingAsync(List<RecordEtlErrorCommand> batch)
    {
        using var drainCts = new CancellationTokenSource(_options.ShutdownDrainTimeout);

        try
        {
            while (await _channel.Reader.WaitToReadAsync(drainCts.Token))
            {
                while (_channel.Reader.TryRead(out var item))
                {
                    batch.Add(item);
                    if (batch.Count >= _options.BatchSize)
                    {
                        await FlushBatchAsync(batch, drainCts.Token);
                    }
                }
            }

            if (batch.Count > 0)
            {
                await FlushBatchAsync(batch, drainCts.Token);
            }
        }
        catch (OperationCanceledException)
        {
            if (batch.Count > 0)
            {
                _logger.LogWarning(
                    "Shutdown drain timeout reached with {RemainingCount} buffered error records still pending.",
                    batch.Count);
            }
        }
    }

    private async Task FlushBatchAsync(List<RecordEtlErrorCommand> batch, CancellationToken cancellationToken)
    {
        if (batch.Count == 0)
        {
            return;
        }

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var errorRepository = scope.ServiceProvider.GetRequiredService<IEtlErrorRepository>();
            await errorRepository.AddErrorsBatchAsync(batch, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Failed to flush batch of {BatchSize} ETL error records.", batch.Count);
        }
        finally
        {
            batch.Clear();
        }
    }
}
