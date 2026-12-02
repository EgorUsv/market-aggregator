using System.Threading.Channels;
using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Model;
using MarketAggregator.Core.Options;
using Microsoft.Extensions.Logging;

namespace MarketAggregator.Application.Buffering;

public sealed partial class TickBuffer
{
    private readonly SourceBuffer[] _buffers;
    private readonly Dictionary<string, SourceBuffer> _byName;
    private readonly Channel<bool> _signals;
    private readonly BufferOptions _options;
    private readonly IPipelineStats _stats;
    private readonly ILogger<TickBuffer> _logger;
    private int _cursor;
    private int _degraded;
    private int _closed;

    public TickBuffer(
        AggregatorOptions aggregator,
        IPipelineStats stats,
        ILogger<TickBuffer> logger)
    {
        ArgumentNullException.ThrowIfNull(aggregator);

        _options = aggregator.Buffer;
        _stats = stats;
        _logger = logger;
        _buffers = [.. aggregator.Sources.Select(CreateBuffer)];
        _byName = _buffers.ToDictionary(static buffer => buffer.Name, StringComparer.Ordinal);
        _signals = Channel.CreateBounded<bool>(new BoundedChannelOptions(1)
        {
            FullMode = BoundedChannelFullMode.DropWrite,
            SingleReader = true,
            SingleWriter = false,
            AllowSynchronousContinuations = false,
        });
    }

    public int Capacity => _buffers.Length * _options.Capacity;

    public int Depth => _buffers.Sum(static buffer => buffer.Depth);

    public bool IsClosed => Volatile.Read(ref _closed) != 0;

    public IReadOnlyList<BufferStatus> Snapshot()
        => [.. _buffers.Select(static buffer => new BufferStatus(
            buffer.Name,
            buffer.Depth,
            buffer.Capacity))];

    public async ValueTask<bool> OfferAsync(Tick tick, CancellationToken ct)
    {
        if (!_byName.TryGetValue(tick.Source, out var buffer))
        {
            _stats.TickDroppedBeforeBuffer(RejectReason.UnknownSource, 1, tick.Source);
            return false;
        }

        if (IsClosed)
        {
            _stats.TickDroppedBeforeBuffer(RejectReason.Shutdown, 1, tick.Source);
            return false;
        }

        OverflowDecision decision;

        try
        {
            decision = await buffer.Strategy.OfferAsync(buffer.Writer, buffer.Reader, tick, ct);
        }
        catch (ChannelClosedException)
        {
            _stats.TickDroppedBeforeBuffer(RejectReason.Shutdown, 1, tick.Source);
            return false;
        }

        switch (decision)
        {
            case OverflowDecision.Accepted:
                Accept(buffer);
                return true;

            case OverflowDecision.DroppedOldest:
                _stats.TickDropped(RejectReason.BufferFull, 1, tick.Source);
                Accept(buffer);
                return true;

            case OverflowDecision.ClosedAfterEviction:
                _stats.TickDropped(RejectReason.Shutdown, 1, tick.Source);
                _stats.TickDroppedBeforeBuffer(RejectReason.Shutdown, 1, tick.Source);
                ReportDepth();
                return false;

            default:
                _stats.TickDroppedBeforeBuffer(RejectReason.Shutdown, 1, tick.Source);
                return false;
        }
    }

    public async ValueTask<bool> WaitToReadAsync(CancellationToken ct)
    {
        while (true)
        {
            if (Depth > 0)
            {
                return true;
            }

            if (!await _signals.Reader.WaitToReadAsync(ct))
            {
                return Depth > 0;
            }

            _signals.Reader.TryRead(out _);
        }
    }

    public async ValueTask<Tick> ReadAsync(CancellationToken ct)
    {
        while (true)
        {
            if (TryRead(out var tick))
            {
                return tick;
            }

            if (!await WaitToReadAsync(ct))
            {
                throw new ChannelClosedException();
            }
        }
    }

    public bool TryRead(out Tick tick)
    {
        for (var offset = 0; offset < _buffers.Length; offset++)
        {
            var index = (_cursor + offset) % _buffers.Length;

            if (_buffers[index].Reader.TryRead(out tick!))
            {
                _cursor = (index + 1) % _buffers.Length;
                return true;
            }
        }

        tick = null!;
        return false;
    }

    public void Complete()
    {
        Interlocked.Exchange(ref _closed, 1);

        foreach (var buffer in _buffers)
        {
            buffer.Writer.TryComplete();
        }

        _signals.Writer.TryComplete();
    }

    private SourceBuffer CreateBuffer(SourceOptions source)
        => new(
            source.Name,
            _options.Capacity,
            OverflowStrategies.Create<Tick>(() => IsClosed));

    private void Accept(SourceBuffer buffer)
    {
        _stats.TickBuffered();
        _signals.Writer.TryWrite(true);
        ReportDepth();
    }

    private void ReportDepth()
    {
        var depth = Depth;
        _stats.SetBufferDepth(depth);
        LogPressure(Capacity <= 0 ? 0 : (double)depth / Capacity);
    }

    private void LogPressure(double fillRatio)
    {
        if (fillRatio < _options.DegradedAtFill)
        {
            if (Interlocked.Exchange(ref _degraded, 0) == 1)
            {
                LogBufferRecovered(_logger, fillRatio, _options.DegradedAtFill);
            }

            return;
        }

        if (Interlocked.Exchange(ref _degraded, 1) == 0)
        {
            LogBufferDegraded(_logger, fillRatio, _options.DegradedAtFill, Capacity);
        }
    }

    private sealed class SourceBuffer
    {
        private readonly Channel<Tick> _channel;

        public SourceBuffer(string name, int capacity, IOverflowStrategy<Tick> strategy)
        {
            Name = name;
            Capacity = capacity;
            Strategy = strategy;
            _channel = Channel.CreateBounded<Tick>(new BoundedChannelOptions(capacity)
            {
                FullMode = BoundedChannelFullMode.Wait,
                SingleReader = false,
                SingleWriter = true,
                AllowSynchronousContinuations = false,
            });
        }

        public string Name { get; }

        public int Capacity { get; }

        public ChannelReader<Tick> Reader => _channel.Reader;

        public ChannelWriter<Tick> Writer => _channel.Writer;

        public int Depth => Reader.Count;

        public IOverflowStrategy<Tick> Strategy { get; }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Buffer fill {FillRatio:P1} crossed threshold {Threshold:P1} (total capacity {Capacity}): overflow strategy engaged")]
    private static partial void LogBufferDegraded(ILogger logger, double fillRatio, double threshold, int capacity);

    [LoggerMessage(Level = LogLevel.Information, Message = "Buffer fill dropped to {FillRatio:P1} (threshold {Threshold:P1})")]
    private static partial void LogBufferRecovered(ILogger logger, double fillRatio, double threshold);
}
