using System.Threading.Channels;
using MarketAggregator.Application.Buffering;
using MarketAggregator.Application.Diagnostics;
using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Model;
using MarketAggregator.Core.Options;
using Microsoft.Extensions.Logging;
using Polly;
using Polly.CircuitBreaker;
using Polly.Retry;

namespace MarketAggregator.Application.Persistence;

public sealed partial class BatchWriter
{
    private readonly TickBuffer _buffer;
    private readonly ITickRepository _repository;
    private readonly IPipelineStats _stats;
    private readonly WriterOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<BatchWriter> _logger;
    private readonly LogThrottle _throttle;
    private readonly CircuitBreakerStateProvider _circuitState = new();
    private readonly ResiliencePipeline _pipeline;
    private readonly List<Tick> _batch;
    private readonly Stack<Slice> _pending = new();

    private int _heldCount;

    public BatchWriter(
        TickBuffer buffer,
        ITickRepository repository,
        IPipelineStats stats,
        IWriteErrorClassifier classifier,
        WriterOptions options,
        TimeProvider timeProvider,
        ILogger<BatchWriter> logger,
        LogThrottle throttle)
    {
        _buffer = buffer;
        _repository = repository;
        _stats = stats;
        _options = options;
        _timeProvider = timeProvider;
        _logger = logger;
        _throttle = throttle;
        _batch = new List<Tick>(options.BatchSize);
        _pipeline = WriteResilience.Build(options, classifier, _circuitState, OnCircuitStateChanged, OnRetry, timeProvider);
    }

    public CircuitState CircuitState => _circuitState.CircuitState;

    public async Task RunAsync(CancellationToken ct)
    {
        try
        {
            if (_batch.Count > 0)
            {
                LogResumingBatch(_logger, _batch.Count);
                await WriteAsync(ct);
            }

            while (await _buffer.WaitToReadAsync(ct))
            {
                var channelCompleted = await AccumulateAsync(ct);

                if (_batch.Count > 0)
                {
                    await WriteAsync(ct);
                }

                if (channelCompleted)
                {
                    break;
                }
            }

            LogDrained(_logger);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            AccountUnwritten();
        }
    }

    private async ValueTask<bool> AccumulateAsync(CancellationToken ct)
    {
        using var linger = new CancellationTokenSource();
        using var lingerTimer = _timeProvider.CreateTimer(CancelSource, linger, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, linger.Token);

        try
        {
            _batch.Add(await _buffer.ReadAsync(ct));
            ReportInFlight();

            if (_options.BatchSize <= 1)
            {
                return false;
            }

            lingerTimer.Change(_options.Linger, Timeout.InfiniteTimeSpan);

            while (_batch.Count < _options.BatchSize)
            {
                if (_buffer.TryRead(out var tick))
                {
                    _batch.Add(tick);
                    ReportInFlight();
                    continue;
                }

                if (!await _buffer.WaitToReadAsync(linked.Token))
                {
                    return true;
                }
            }
        }
        catch (OperationCanceledException) when (linger.IsCancellationRequested && !ct.IsCancellationRequested)
        {
        }
        catch (ChannelClosedException)
        {
            return true;
        }

        return false;
    }

    private void ReportInFlight()
    {
        _stats.SetUpcomingInFlight(_batch.Count);
        _stats.SetBufferDepth(_buffer.Depth);
    }

    private async Task WriteAsync(CancellationToken ct)
    {
        var startedAt = _timeProvider.GetTimestamp();
        var ticks = _batch.ToArray();
        var remaining = ticks.Length;

        _stats.SetUpcomingInFlight(remaining);
        _stats.SetWriteHeld(true);

        _pending.Clear();
        _pending.Push(new Slice(ticks, 0, ticks.Length));

        try
        {
            while (_pending.TryPeek(out var slice))
            {
                Volatile.Write(ref _heldCount, remaining);

                var inserted = await TryWriteSliceAsync(slice, ct);
                _pending.Pop();

                if (inserted is { } count)
                {
                    _stats.TickWritten(count);
                    _stats.DuplicateInDatabase(slice.Count - count);
                    LogBatchWritten(_logger, count, slice.Count - count);
                }
                else if (slice.Count == 1)
                {
                    _stats.TickPoisoned(1);
                    LogPoisonedTick(slice[0]);
                }
                else
                {
                    var half = slice.Count / 2;
                    _pending.Push(new Slice(slice.Array, slice.Offset + half, slice.Count - half));
                    _pending.Push(new Slice(slice.Array, slice.Offset, half));
                    continue;
                }

                remaining -= slice.Count;
                _stats.SetUpcomingInFlight(remaining);
            }

            var elapsed = _timeProvider.GetElapsedTime(startedAt);
            if (elapsed >= _options.StalledAfter)
            {
                LogWritesResumed(_logger, elapsed.TotalMilliseconds, ticks.Length);
            }

            _batch.Clear();
        }
        catch
        {
            _batch.Clear();
            foreach (var slice in _pending)
            {
                for (var i = 0; i < slice.Count; i++)
                {
                    _batch.Add(slice[i]);
                }
            }

            _pending.Clear();
            throw;
        }
        finally
        {
            _stats.SetWriteHeld(false);
            _stats.SetUpcomingInFlight(_batch.Count);
        }
    }

    private async Task<int?> TryWriteSliceAsync(Slice slice, CancellationToken ct)
    {
        try
        {
            return await _pipeline.ExecuteAsync(
                static async (state, token) => await state.Repository.InsertBatchAsync(state.Slice, token),
                (Repository: _repository, Slice: (IReadOnlyList<Tick>)slice),
                ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception error)
        {
            var decision = _throttle.Decide("writer|permanent");
            if (decision.ShouldLog)
            {
                LogPermanentError(_logger, slice.Count, error.Message, decision.SuppressedSinceLast);
            }

            return null;
        }
    }

    private ValueTask OnRetry(OnRetryArguments<object> args)
    {
        _stats.WriteRetried();

        var decision = _throttle.Decide("writer|holding");
        if (decision.ShouldLog)
        {
            LogHolding(
                _logger,
                Volatile.Read(ref _heldCount),
                _buffer.Depth,
                args.RetryDelay.TotalMilliseconds,
                Describe(args.Outcome.Exception),
                decision.SuppressedSinceLast);
        }

        return default;
    }

    public void AccountUnwritten()
    {
        while (_buffer.TryRead(out var tick))
        {
            _batch.Add(tick);
        }

        var dropped = _batch.Count;
        _batch.Clear();

        _stats.SetUpcomingInFlight(0);
        _stats.SetBufferDepth(_buffer.Depth);

        if (dropped == 0)
        {
            return;
        }

        _stats.TickDropped(RejectReason.Shutdown, dropped);
        LogDroppedOnShutdown(_logger, dropped);
    }

    private void LogPoisonedTick(Tick tick)
    {
        var decision = _throttle.Decide("writer|poison");
        if (decision.ShouldLog)
        {
            LogPoisoned(_logger, tick.Source, tick.Ticker, tick.Price, tick.Volume, tick.Timestamp, decision.SuppressedSinceLast);
        }
    }

    private void OnCircuitStateChanged(CircuitState state)
    {
        _stats.SetDbCircuitState(state switch
        {
            CircuitState.Open => DbCircuitState.Open,
            CircuitState.HalfOpen => DbCircuitState.HalfOpen,
            _ => DbCircuitState.Closed,
        });

        LogCircuitStateChanged(_logger, state.ToString());
    }

    private static string Describe(Exception? error)
    {
        if (error is null)
        {
            return "unknown error";
        }

        var types = error.GetType().Name;
        for (var inner = error.InnerException; inner is not null; inner = inner.InnerException)
        {
            types += "/" + inner.GetType().Name;
        }

        return $"{types}: {error.Message}";
    }

    private static void CancelSource(object? state) => ((CancellationTokenSource)state!).Cancel();

    private readonly struct Slice(Tick[] array, int offset, int count) : IReadOnlyList<Tick>
    {
        public Tick[] Array { get; } = array;

        public int Offset { get; } = offset;

        public int Count { get; } = count;

        public Tick this[int index] => Array[Offset + index];

        public IEnumerator<Tick> GetEnumerator()
        {
            for (var i = 0; i < Count; i++)
            {
                yield return Array[Offset + i];
            }
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Wrote {Inserted} rows, database duplicates {Duplicates}")]
    private static partial void LogBatchWritten(ILogger logger, int inserted, int duplicates);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Permanent write error for {Count} ticks ({Error}): splitting to isolate the refused rows. Suppressed similar: {Suppressed}")]
    private static partial void LogPermanentError(ILogger logger, int count, string error, long suppressed);

    [LoggerMessage(Level = LogLevel.Error, Message = "Tick refused by the database and counted as poisoned: {Source} {Ticker} price={Price} volume={Volume} ts={Timestamp:O}. Suppressed similar: {Suppressed}")]
    private static partial void LogPoisoned(ILogger logger, string source, string ticker, decimal price, decimal volume, DateTimeOffset timestamp, long suppressed);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Database is unavailable: holding {Count} ticks (buffer depth {Depth}) and not reading further; next attempt in {DelayMs} ms ({Error}). Suppressed similar: {Suppressed}")]
    private static partial void LogHolding(ILogger logger, int count, int depth, double delayMs, string error, long suppressed);

    [LoggerMessage(Level = LogLevel.Information, Message = "Database is back after {ElapsedMs} ms: the held batch of {Count} ticks is written, draining the buffer")]
    private static partial void LogWritesResumed(ILogger logger, double elapsedMs, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Resuming after a writer restart: writing the {Count} ticks taken from the buffer before the failure")]
    private static partial void LogResumingBatch(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Circuit breaker state: {State}")]
    private static partial void LogCircuitStateChanged(ILogger logger, string state);

    [LoggerMessage(Level = LogLevel.Critical, Message = "Shutdown: the remaining {Dropped} buffered ticks were dropped and accounted")]
    private static partial void LogDroppedOnShutdown(ILogger logger, long dropped);

    [LoggerMessage(Level = LogLevel.Information, Message = "Buffer drained and fully written, drain complete")]
    private static partial void LogDrained(ILogger logger);
}
