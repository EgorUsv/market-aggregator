using MarketAggregator.Simulator.Faults;
using MarketAggregator.Simulator.Formats;
using MarketAggregator.Simulator.Streaming;

namespace MarketAggregator.Simulator.Generation;

public sealed partial class QuoteGenerator : BackgroundService
{
    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Quote generator ready: format={Format}, symbols={Symbols}; idle until the first /chaos/rate call")]
    private static partial void LogStarted(ILogger logger, string format, string symbols);

    [LoggerMessage(EventId = 2, Level = LogLevel.Information, Message = "Quote generator stopped")]
    private static partial void LogStopped(ILogger logger);

    private static readonly TimeSpan ScheduleInterval = TimeSpan.FromMilliseconds(10);
    private const long TicksPerMicrosecond = 10;
    private const double MaxWindowSeconds = 0.1;
    private const long MaxDriftTicks = 4 * TimeSpan.TicksPerMillisecond * 100;
    private const long DriftStepTicks = TimeSpan.TicksPerMillisecond / 5;

    private readonly SimulatorOptions _options;
    private readonly IQuoteFormatter _formatter;
    private readonly SubscriberRegistry _registry;
    private readonly RecentQuotesRing _ring;
    private readonly FaultStateStore _faults;
    private readonly ILogger<QuoteGenerator> _logger;
    private readonly string[] _symbols;
    private readonly Dictionary<string, RandomWalkPriceModel> _models;
    private readonly string _formatName;
    private readonly string _symbolList;
    private readonly List<PublishedMessage> _duplicates = [];
    private DateTimeOffset _nextHeartbeat;
    private DateTimeOffset _nextDuplicate;
    private double _pendingTicks;
    private long _driftTicks;
    private DateTimeOffset _lastTimestamp = DateTimeOffset.UnixEpoch;

    public QuoteGenerator(
        SimulatorOptions options,
        IQuoteFormatter formatter,
        SubscriberRegistry registry,
        RecentQuotesRing ring,
        FaultStateStore faults,
        ILogger<QuoteGenerator> logger)
    {
        _options = options;
        _formatter = formatter;
        _registry = registry;
        _ring = ring;
        _faults = faults;
        _logger = logger;
        _symbols = options.Symbols;
        _formatName = formatter.Format.ToString();
        _symbolList = string.Join(", ", _symbols);
        _models = new Dictionary<string, RandomWalkPriceModel>(_symbols.Length, StringComparer.Ordinal);

        foreach (var symbol in _symbols)
        {
            _models[symbol] = RandomWalkPriceModel.ForSymbol(symbol);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        LogStarted(_logger, _formatName, _symbolList);
        _nextHeartbeat = DateTimeOffset.UtcNow + _options.HeartbeatInterval;
        _nextDuplicate = DateTimeOffset.UtcNow + _options.PeriodicDuplicateInterval;
        var lastRun = Environment.TickCount64;

        try
        {
            using var timer = new PeriodicTimer(ScheduleInterval);
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                var now = Environment.TickCount64;

                var elapsed = Math.Clamp((now - lastRun) / 1000.0, 0.0, MaxWindowSeconds);
                lastRun = now;

                EmitQuotes(elapsed);
                EmitHeartbeat();
                EmitPeriodicDuplicates();
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        finally
        {
            LogStopped(_logger);
        }
    }

    private void EmitQuotes(double elapsedSeconds)
    {
        var state = _faults.Current;
        if (state.Frozen || state.TicksPerSecond <= 0)
        {
            _pendingTicks = 0;
            return;
        }

        _pendingTicks += state.TicksPerSecond * elapsedSeconds;
        var due = (int)_pendingTicks;
        if (due <= 0)
        {
            return;
        }

        _pendingTicks -= due;

        var timestamp = BaseTimestamp();
        var limit = _formatter.MaxQuotesPerMessage;

        for (var emitted = 0; emitted < due;)
        {
            var size = limit == 1 ? 1 : Math.Min(Random.Shared.Next(1, limit + 1), due - emitted);
            var quotes = new QuoteSample[size];
            for (var i = 0; i < size; i++)
            {
                quotes[i] = NextQuote(timestamp.AddTicks((emitted + i) * TicksPerMicrosecond));
            }

            Publish(_formatter.Serialize(quotes), quotes);
            emitted += size;
        }
    }

    private void EmitHeartbeat()
    {
        if (_faults.Current.Frozen)
        {
            _nextHeartbeat = DateTimeOffset.UtcNow + _options.HeartbeatInterval;
            return;
        }

        if (_nextHeartbeat > DateTimeOffset.UtcNow)
        {
            return;
        }

        _nextHeartbeat = DateTimeOffset.UtcNow + _options.HeartbeatInterval;

        if (_formatter.SerializeHeartbeat() is not { } heartbeat)
        {
            return;
        }

        _registry.Broadcast(new PublishedMessage(heartbeat, [], StreamKind.Heartbeat));
    }

    private void EmitPeriodicDuplicates()
    {
        var state = _faults.Current;
        if (_options.PeriodicDuplicateInterval <= TimeSpan.Zero || state.Frozen || state.TicksPerSecond <= 0)
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        if (_nextDuplicate > now)
        {
            return;
        }

        _nextDuplicate = now + _options.PeriodicDuplicateInterval;

        _duplicates.Clear();
        _ring.CopyLatest(_duplicates, _options.PeriodicDuplicateCount);
        foreach (var frame in _duplicates)
        {
            _registry.Broadcast(frame);
        }
    }

    private void Publish(byte[] payload, IReadOnlyList<QuoteSample> quotes)
    {
        var message = new PublishedMessage(payload, quotes);
        _ring.Add(message);
        _registry.Broadcast(message);
    }

    private QuoteSample NextQuote(DateTimeOffset timestamp)
    {
        var symbol = _symbols[Random.Shared.Next(_symbols.Length)];
        var model = _models[symbol];
        return new QuoteSample(symbol, model.NextPrice(), model.NextVolume(), timestamp);
    }

    private DateTimeOffset BaseTimestamp()
    {
        _driftTicks = Math.Clamp(_driftTicks + Random.Shared.NextInt64(-DriftStepTicks, DriftStepTicks), -MaxDriftTicks, MaxDriftTicks);
        var candidate = DateTimeOffset.UtcNow.AddTicks(_driftTicks);
        _lastTimestamp = candidate > _lastTimestamp ? candidate : _lastTimestamp.AddTicks(1);
        return _lastTimestamp;
    }
}
