using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Model;
using System.Threading.Channels;

namespace MarketAggregator.Application.Services;

public sealed class AggregationOrchestrator : IAsyncDisposable
{
    private const int MaxBatchSize = 1_000;
    private const string ComponentName = "tick-channel";

    private readonly ITickRepository _repository;
    private readonly TickProcessor _processor;
    private readonly IBackpressureMonitor _monitor;
    private readonly IOverflowStrategy<Tick> _overflow;
    private readonly Channel<Tick> _channel;
    private readonly Task _consumerTask;
    private readonly CancellationTokenSource _cts = new();

    public AggregationOrchestrator(
        ITickRepository repository,
        TickProcessor processor,
        IBackpressureMonitor monitor,
        IOverflowStrategy<Tick> overflow,
        int channelCapacity = 50_000)
    {
        _repository = repository;
        _processor = processor;
        _monitor = monitor;
        _overflow = overflow;

        _channel = Channel.CreateBounded<Tick>(new BoundedChannelOptions(channelCapacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false
        });

        _consumerTask = Task.Run(() => RunConsumerAsync(_cts.Token));
    }

    public async ValueTask<bool> OfferTickAsync(Tick tick, CancellationToken ct = default)
    {
        if (!_processor.Process(tick, ct))
            return false;

        if (!_channel.Writer.TryWrite(tick))
        {
            _monitor.OnPressureDetected(ComponentName, 1.0, BackpressureReason.ChannelFull);
            var offered = await _overflow.TryOfferAsync(tick, ct);
            if (!offered)
            {
                _monitor.OnItemRejected(ComponentName, BackpressureReason.OverflowFull);
            }
            return offered;
        }

        return true;
    }

    private async Task RunConsumerAsync(CancellationToken ct)
    {
        var batch = new List<Tick>(MaxBatchSize);

        while (await _channel.Reader.WaitToReadAsync(ct))
        {
            batch.Clear();

            while (batch.Count < MaxBatchSize && _channel.Reader.TryRead(out var tick))
            {
                batch.Add(tick);
            }

            if (batch.Count > 0)
            {
                try
                {
                    await _repository.InsertBatchAsync(batch, ct);
                    _monitor.OnPressureRelieved(ComponentName);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch
                {
                    _monitor.OnItemRejected(ComponentName, BackpressureReason.DbWriteSlow, batch.Count);
                }
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        _channel.Writer.TryComplete();

        using var shutdownCts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            await _consumerTask.WaitAsync(shutdownCts.Token);
        }
        catch (OperationCanceledException)
        {
            _cts.Cancel();
            try
            {
                await _consumerTask;
            }
            catch (OperationCanceledException)
            {
            }

            var remaining = _channel.Reader.Count;
            if (remaining > 0)
            {
                _monitor.OnItemRejected(ComponentName, BackpressureReason.Other, remaining);
            }
        }

        _cts.Dispose();
    }
}
