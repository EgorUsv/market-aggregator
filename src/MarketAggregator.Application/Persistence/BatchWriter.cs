using System.Threading.Channels;
using MarketAggregator.Application.Buffering;
using MarketAggregator.Application.Diagnostics;
using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Model;
using MarketAggregator.Core.Options;
using Microsoft.Extensions.Logging;
using Polly;
using Polly.CircuitBreaker;

namespace MarketAggregator.Application.Persistence;

public sealed partial class BatchWriter
{
    private readonly TickBuffer _buffer;
    private readonly ITickRepository _repository;
    private readonly IPipelineStats _stats;
    private readonly IWriteErrorClassifier _classifier;
    private readonly WriterOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<BatchWriter> _logger;
    private readonly LogThrottle _throttle;
    private readonly CircuitBreakerStateProvider _circuitState = new();
    private readonly ResiliencePipeline _pipeline;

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
        _classifier = classifier;
        _options = options;
        _timeProvider = timeProvider;
        _logger = logger;
        _throttle = throttle;
        _pipeline = WriteResilience.Build(options, classifier, _circuitState, OnCircuitStateChanged);
    }

    public CircuitState CircuitState => _circuitState.CircuitState;

    public async Task RunAsync(CancellationToken ct)
    {
        var batch = new List<Tick>(_options.BatchSize);

        try
        {
            while (await _buffer.WaitToReadAsync(ct))
            {
                batch.Clear();
                var channelCompleted = await AccumulateAsync(batch, ct);

                if (batch.Count > 0)
                {
                    await WriteAsync(batch, ct);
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
            await DropRemainderAsync(batch);
        }
    }

    private async ValueTask<bool> AccumulateAsync(List<Tick> batch, CancellationToken ct)
    {
        batch.Add(await _buffer.ReadAsync(ct));
        ReportInFlight(batch);

        if (_options.BatchSize <= 1)
        {
            return false;
        }

        using var linger = new CancellationTokenSource();
        using var lingerTimer = _timeProvider.CreateTimer(CancelSource, linger, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, linger.Token);

        lingerTimer.Change(_options.Linger, Timeout.InfiniteTimeSpan);

        try
        {
            while (batch.Count < _options.BatchSize)
            {
                if (_buffer.TryRead(out var tick))
                {
                    batch.Add(tick);
                    ReportInFlight(batch);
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

    private void ReportInFlight(List<Tick> batch)
    {
        _stats.SetUpcomingInFlight(batch.Count);
        _stats.SetBufferDepth(_buffer.Depth);
    }

    private async Task WriteAsync(List<Tick> batch, CancellationToken ct)
    {
        _stats.SetUpcomingInFlight(batch.Count);
        _stats.SetWriteHeld(true);

        var startedAt = _timeProvider.GetTimestamp();
        var delay = _options.Retry.BaseDelay;

        try
        {
            while (true)
            {
                try
                {
                    var inserted = await _pipeline.ExecuteAsync(
                        static async (state, token) => await state.Repository.InsertBatchAsync(state.Batch, token),
                        (Repository: _repository, Batch: (IReadOnlyList<Tick>)batch),
                        ct);

                    var elapsed = _timeProvider.GetElapsedTime(startedAt);

                    _stats.TickWritten(inserted);
                    _stats.DuplicateInDatabase(batch.Count - inserted);
                    _stats.SetWriteHeld(false);
                    LogBatchWritten(_logger, inserted, batch.Count - inserted);

                    if (elapsed >= _options.StalledAfter)
                    {
                        LogWritesResumed(_logger, elapsed.TotalMilliseconds, batch.Count);
                    }

                    return;
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                // A BrokenCircuitException means the circuit is open and the call was not made.
                // That is NOT a permanent error (the database may well come back), so it must not be
                // poisoned here. Exclude it so it falls through to the retry branch below, which holds
                // the batch and backs off until the circuit transitions to HalfOpen. This keeps
                // backpressure so the buffer fills and DropOldest sheds only overflow, instead of
                // discarding the whole buffer on every open-circuit attempt.
                catch (Exception error) when (!_classifier.IsTransient(error) && error is not OperationCanceledException && error is not BrokenCircuitException)
                {
                    _stats.TickPoisoned(batch.Count);

                    var decision = _throttle.Decide("writer|poison");
                    if (decision.ShouldLog)
                    {
                        LogPoisoned(_logger, batch.Count, error.Message, decision.SuppressedSinceLast);
                    }

                    return;
                }
                catch (Exception error) when (error is OperationCanceledException)
                {
                    throw;
                }
                catch (Exception error)
                {
                    _stats.WriteRetried();

                    var decision = _throttle.Decide("writer|holding");
                    if (decision.ShouldLog)
                    {
                        var depth = _buffer.Depth;

                        LogHolding(
                            _logger,
                            batch.Count,
                            depth,
                            delay.TotalMilliseconds,
                            error.Message,
                            decision.SuppressedSinceLast);
                    }

                    await Task.Delay(delay, _timeProvider, ct);
                    delay = NextDelay(delay);
                }
            }
        }
        finally
        {
            _stats.SetWriteHeld(false);
            _stats.SetUpcomingInFlight(0);
        }
    }

    private TimeSpan NextDelay(TimeSpan current)
    {
        if (current >= _options.Retry.MaxDelay)
        {
            return _options.Retry.MaxDelay;
        }

        var next = TimeSpan.FromTicks(Math.Min(current.Ticks * 2, _options.Retry.MaxDelay.Ticks));
        return _options.Retry.UseJitter
            ? TimeSpan.FromTicks((long)(next.Ticks * (0.5 + _random.NextDouble() * 0.5)))
            : next;
    }

    private static readonly Random _random = new();

    private async Task DropRemainderAsync(List<Tick> batch)
    {
        while (_buffer.TryRead(out var tick))
        {
            batch.Add(tick);
        }

        _stats.SetUpcomingInFlight(0);
        _stats.SetBufferDepth(_buffer.Depth);

        if (batch.Count == 0)
        {
            return;
        }

        _stats.TickDropped(RejectReason.Shutdown, batch.Count);
        LogDroppedOnShutdown(_logger, batch.Count);
        batch.Clear();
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

    private static void CancelSource(object? state) => ((CancellationTokenSource)state!).Cancel();

    [LoggerMessage(Level = LogLevel.Debug, Message = "Wrote {Inserted} rows, database duplicates {Duplicates}")]
    private static partial void LogBatchWritten(ILogger logger, int inserted, int duplicates);

    [LoggerMessage(Level = LogLevel.Error, Message = "Permanent write error: dropped a batch of {Count} ticks as poisoned ({Error}). Suppressed similar: {Suppressed}")]
    private static partial void LogPoisoned(ILogger logger, int count, string error, long suppressed);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Database is unavailable: holding {Count} ticks (buffer depth {Depth}) and not reading further; next attempt in {DelayMs} ms ({Error}). Suppressed similar: {Suppressed}")]
    private static partial void LogHolding(ILogger logger, int count, int depth, double delayMs, string error, long suppressed);

    [LoggerMessage(Level = LogLevel.Information, Message = "Database is back after {ElapsedMs} ms: writing the held batch of {Count} ticks, then draining the buffer")]
    private static partial void LogWritesResumed(ILogger logger, double elapsedMs, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Circuit breaker state: {State}")]
    private static partial void LogCircuitStateChanged(ILogger logger, string state);

    [LoggerMessage(Level = LogLevel.Critical, Message = "Shutdown: the remaining {Dropped} buffered ticks were dropped and accounted")]
    private static partial void LogDroppedOnShutdown(ILogger logger, long dropped);

    [LoggerMessage(Level = LogLevel.Information, Message = "Buffer drained and fully written, drain complete")]
    private static partial void LogDrained(ILogger logger);
}
