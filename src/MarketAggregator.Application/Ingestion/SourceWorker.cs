using MarketAggregator.Application.Diagnostics;
using MarketAggregator.Application.Services;
using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Model;
using MarketAggregator.Core.Options;
using Microsoft.Extensions.Logging;
using Polly;
using Polly.Retry;

namespace MarketAggregator.Application.Ingestion;

public sealed partial class SourceWorker
{
    private const int PreviewBytes = 64;

    private readonly SourceDescriptor _source;
    private readonly IExchangeConnectionFactory _factory;
    private readonly IQuoteParser _parser;
    private readonly ITickConsumer _consumer;
    private readonly ISourceStatusRegistry _statuses;
    private readonly IPipelineStats _stats;
    private readonly IngestionOptions _ingestion;
    private readonly ReconnectOptions _reconnectOptions;
    private readonly TimeSpan _sourceCloseTimeout;
    private readonly FormatDriftDetector _drift;
    private readonly LogThrottle _throttle;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger _logger;
    private readonly ParseOutput _output = new();
    private readonly ResiliencePipeline _reconnect;
    private SessionStats _session;
    private bool _inDrift;

    public SourceWorker(
        SourceDescriptor source,
        IExchangeConnectionFactory factory,
        IQuoteParser parser,
        ITickConsumer consumer,
        ISourceStatusRegistry statuses,
        IPipelineStats stats,
        IngestionOptions ingestion,
        TimeSpan sourceCloseTimeout,
        FormatDriftDetector drift,
        LogThrottle throttle,
        TimeProvider timeProvider,
        ILogger logger)
    {
        _source = source;
        _factory = factory;
        _parser = parser;
        _consumer = consumer;
        _statuses = statuses;
        _stats = stats;
        _ingestion = ingestion;
        _reconnectOptions = ingestion.Reconnect;
        _sourceCloseTimeout = sourceCloseTimeout;
        _drift = drift;
        _throttle = throttle;
        _timeProvider = timeProvider;
        _logger = logger;
        _session = new SessionStats(timeProvider);
        _reconnect = BuildReconnectPipeline();
    }

    private enum SessionOutcome
    {
        Stopped,
        RemoteClosed,
        IdleTimeout,
        ConnectTimeout,
        Transport,
    }

    public async Task RunAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                if (!await RunGenerationAsync(ct))
                {
                    break;
                }

                await Task.Delay(_reconnectOptions.InitialDelay, _timeProvider, ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        finally
        {
            _statuses.Update(_source, SourceState.Stopped, detail: null);
            LogSourceStopped(_logger, _source.Name, _session.Messages);
        }
    }

    private async Task<bool> RunGenerationAsync(CancellationToken ct)
    {
        try
        {
            await _reconnect.ExecuteAsync(
                async token =>
                {
                    var outcome = await RunSessionAsync(token);

                    if (outcome == SessionOutcome.Stopped)
                    {
                        return;
                    }

                    if (_session.IsStable(_ingestion.StableSessionAfter))
                    {
                        throw new StableSessionException(outcome);
                    }

                    throw new SessionEndedException(outcome);
                },
                ct);

            return false;
        }
        catch (StableSessionException stable)
        {
            OnSessionEnded(stable.Description, _reconnectOptions.InitialDelay);
            return true;
        }
    }

    private ResiliencePipeline BuildReconnectPipeline()
        => new ResiliencePipelineBuilder { TimeProvider = _timeProvider }
            .AddRetry(new RetryStrategyOptions
            {
                ShouldHandle = new PredicateBuilder().Handle<SessionEndedException>(),
                BackoffType = DelayBackoffType.Exponential,
                Delay = _reconnectOptions.InitialDelay,
                MaxDelay = _reconnectOptions.MaxDelay,
                MaxRetryAttempts = int.MaxValue,
                UseJitter = _reconnectOptions.UseJitter,
                OnRetry = OnReconnect,
            })
            .Build();

    private ValueTask OnReconnect(OnRetryArguments<object> args)
    {
        if (args.Outcome.Exception is not SessionEndedException ended)
        {
            return default;
        }

        OnSessionEnded(ended.Description, args.RetryDelay);
        return default;
    }

    private void OnSessionEnded(string description, TimeSpan delay)
    {
        _stats.Reconnected(_source.Name);
        _statuses.Update(_source, SourceState.BackingOff, description);
        LogReconnectScheduled(_logger, _source.Name, description, delay.TotalMilliseconds);
    }

    private async Task<SessionOutcome> RunSessionAsync(CancellationToken ct)
    {
        _session = new SessionStats(_timeProvider);
        IExchangeConnection? connection = null;

        try
        {
            connection = await ConnectAsync(ct);
            _statuses.Update(_source, SourceState.Connected, detail: null);
            LogSourceConnected(_logger, _source.Name, _source.Url);

            return await ReceiveLoopAsync(connection, _session, ct);
        }
        catch (ConnectTimeoutException) when (!ct.IsCancellationRequested)
        {
            LogConnectTimeout(_logger, _source.Name, _ingestion.ConnectTimeout.TotalMilliseconds);
            return SessionOutcome.ConnectTimeout;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            LogSessionFailed(_logger, _source.Name, ex);
            return SessionOutcome.Transport;
        }
        finally
        {
            if (connection is not null)
            {
                await CloseQuietlyAsync(connection);
            }
        }
    }

    private async Task<IExchangeConnection> ConnectAsync(CancellationToken ct)
    {
        using var timeout = new CancellationTokenSource();
        using var timer = _timeProvider.CreateTimer(Cancel, timeout, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);

        timer.Change(_ingestion.ConnectTimeout, Timeout.InfiniteTimeSpan);

        try
        {
            return await _factory.ConnectAsync(_source, linked.Token);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            throw new ConnectTimeoutException(_source.Name);
        }
    }

    private async Task<SessionOutcome> ReceiveLoopAsync(IExchangeConnection connection, SessionStats session, CancellationToken ct)
    {
        using var idle = new CancellationTokenSource();
        using var idleTimer = _timeProvider.CreateTimer(Cancel, idle, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        using var idleOnStop = ct.Register(Cancel, idle);

        while (true)
        {
            ct.ThrowIfCancellationRequested();

            if (idle.IsCancellationRequested && !ct.IsCancellationRequested)
            {
                LogIdleTimeout(_logger, _source.Name, _ingestion.IdleTimeout.TotalMilliseconds, session.Messages);
                return SessionOutcome.IdleTimeout;
            }

            idleTimer.Change(_ingestion.IdleTimeout, Timeout.InfiniteTimeSpan);

            ExchangeMessage? message;
            try
            {
                message = await connection.ReceiveAsync(idle.Token);
            }
            catch (OperationCanceledException) when (idle.IsCancellationRequested && !ct.IsCancellationRequested)
            {
                LogIdleTimeout(_logger, _source.Name, _ingestion.IdleTimeout.TotalMilliseconds, session.Messages);
                return SessionOutcome.IdleTimeout;
            }

            if (message is null)
            {
                LogRemoteClosed(_logger, _source.Name, session.Messages);
                return SessionOutcome.RemoteClosed;
            }

            session.MarkActivity();

            idleTimer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

            if (!await HandleMessageAsync(message.Value, ct))
            {
                return SessionOutcome.Stopped;
            }
        }
    }

    private async ValueTask<bool> HandleMessageAsync(ExchangeMessage message, CancellationToken ct)
    {
        _stats.MessageReceived(_source.Name);
        var rejected = false;

        try
        {
            if (message.Kind != ExchangeMessageKind.Text)
            {
                var reason = message.Kind == ExchangeMessageKind.Binary
                    ? RejectReason.UnexpectedBinary
                    : RejectReason.TooLarge;

                _stats.MessageRejected(_source.Name, reason);
                rejected = true;
                LogRejected(reason, ReadOnlyMemory<byte>.Empty);
            }
            else
            {
                _output.Reset();
                var receivedAt = _timeProvider.GetUtcNow();
                var result = _parser.Parse(message.Payload.Span, _source.Name, receivedAt, _output);

                switch (result.Status)
                {
                    case ParseStatus.Ignored:
                        _stats.MessageIgnored(_source.Name, result.MessageType);
                        break;
                    case ParseStatus.Rejected:
                        _stats.MessageRejected(_source.Name, result.Reason);
                        rejected = true;
                        LogRejected(result.Reason, message.Payload);
                        break;
                    default:
                        rejected = await DispatchQuotesAsync(ct);
                        break;
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            _stats.MessageRejected(_source.Name, RejectReason.ParserException);
            rejected = true;
            LogParserCrash(_logger, _source.Name, ex);
        }

        UpdateDrift(rejected);
        return _consumer.IsAccepting;
    }

    private async ValueTask<bool> DispatchQuotesAsync(CancellationToken ct)
    {
        foreach (var reason in _output.Rejections)
        {
            _stats.TickRejected(_source.Name, reason);
        }

        _stats.TicksExtracted(_source.Name, _output.AcceptedCount + _output.Rejections.Count);

        var anyRejected = _output.Rejections.Count > 0;
        var quotes = _output.Quotes;

        for (var i = 0; i < quotes.Count; i++)
        {
            try
            {
                var outcome = await _consumer.ConsumeAsync(quotes[i], ct);
                anyRejected |= outcome == TickProcessOutcome.Rejected;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                _stats.TickDroppedBeforeBuffer(RejectReason.Shutdown, quotes.Count - i, _source.Name);
                throw;
            }
        }

        return anyRejected;
    }

    private void UpdateDrift(bool rejected)
    {
        var drifting = _drift.Record(rejected);
        if (drifting == _inDrift)
        {
            return;
        }

        _inDrift = drifting;

        if (drifting)
        {
            _statuses.Update(_source, SourceState.FormatDrift, $"{_drift.RejectRatio:P0} messages rejected in the window");
            LogFormatDrift(_logger, _source.Name, _drift.RejectRatio);
        }
        else
        {
            _statuses.Update(_source, SourceState.Connected, detail: null);
            LogFormatDriftRecovered(_logger, _source.Name, _drift.RejectRatio);
        }
    }

    private async Task CloseQuietlyAsync(IExchangeConnection connection)
    {
        try
        {
            using var timeout = new CancellationTokenSource();
            using var timer = _timeProvider.CreateTimer(Cancel, timeout, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            timer.Change(_sourceCloseTimeout, Timeout.InfiniteTimeSpan);
            await connection.CloseAsync(timeout.Token);
        }
        catch (Exception ex)
        {
            LogCloseFailed(_logger, _source.Name, ex);
        }
        finally
        {
            try
            {
                await connection.DisposeAsync();
            }
            catch (Exception ex)
            {
                LogDisposeFailed(_logger, _source.Name, ex);
            }
        }
    }

    private void LogRejected(RejectReason reason, ReadOnlyMemory<byte> payload)
    {
        var key = $"{_source.Name}|{reason.ToMetricTag()}";
        var decision = _throttle.Decide(key);

        if (!decision.ShouldLog)
        {
            return;
        }

        if (payload.IsEmpty)
        {
            LogMessageRejected(_logger, _source.Name, reason.ToMetricTag(), null, decision.SuppressedSinceLast);
            return;
        }

        LogMessageRejected(_logger, _source.Name, reason.ToMetricTag(), Preview(payload), decision.SuppressedSinceLast);
    }

    private static string Preview(ReadOnlyMemory<byte> payload)
    {
        var span = payload.Span;
        var length = Math.Min(span.Length, PreviewBytes);
        Span<char> chars = stackalloc char[length];

        for (var i = 0; i < length; i++)
        {
            var c = (char)span[i];
            chars[i] = c is >= ' ' and <= '~' ? c : '.';
        }

        return span.Length > PreviewBytes ? new string(chars) + "..." : new string(chars);
    }

    private static string Describe(SessionOutcome outcome) => outcome switch
    {
        SessionOutcome.IdleTimeout => "idle timeout",
        SessionOutcome.ConnectTimeout => "connect timeout",
        SessionOutcome.RemoteClosed => "source closed the connection",
        SessionOutcome.Transport => "transport failure",
        _ => "shutdown",
    };

    private static void Cancel(object? state) => ((CancellationTokenSource)state!).Cancel();

    private sealed class SessionEndedException(SessionOutcome outcome)
        : Exception($"Source session ended: {Describe(outcome)}")
    {
        public string Description => Describe(outcome);
    }

    private sealed class StableSessionException(SessionOutcome outcome)
        : Exception($"Stable source session ended: {Describe(outcome)}")
    {
        public string Description => Describe(outcome);
    }

    private sealed class ConnectTimeoutException(string sourceName) : Exception($"Connect timeout for {sourceName}");

    [LoggerMessage(Level = LogLevel.Information, Message = "Source {Source} connected ({Url})")]
    private static partial void LogSourceConnected(ILogger logger, string source, string url);

    [LoggerMessage(Level = LogLevel.Information, Message = "Source {Source} disconnected: {Reason}. Reconnecting in {DelayMs} ms")]
    private static partial void LogReconnectScheduled(ILogger logger, string source, string reason, double delayMs);

    [LoggerMessage(Level = LogLevel.Information, Message = "Source {Source} stopped, messages in the last session: {Messages}")]
    private static partial void LogSourceStopped(ILogger logger, string source, int messages);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Source {Source} closed the connection after {Messages} messages")]
    private static partial void LogRemoteClosed(ILogger logger, string source, int messages);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Source {Source} sent no data for {IdleMs} ms (messages received: {Messages}): connection is stalled, reconnecting")]
    private static partial void LogIdleTimeout(ILogger logger, string source, double idleMs, int messages);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Connect timeout for source {Source} ({TimeoutMs} ms)")]
    private static partial void LogConnectTimeout(ILogger logger, string source, double timeoutMs);

    [LoggerMessage(Level = LogLevel.Error, Message = "Source session for {Source} failed, reconnecting")]
    private static partial void LogSessionFailed(ILogger logger, string source, Exception error);

    [LoggerMessage(Level = LogLevel.Error, Message = "Source {Source}: message rejected ({Reason}), preview: {Preview}. Suppressed similar: {Suppressed}")]
    private static partial void LogMessageRejected(ILogger logger, string source, string reason, string? preview, long suppressed);

    [LoggerMessage(Level = LogLevel.Error, Message = "Source {Source}: parser threw, message skipped without reconnect")]
    private static partial void LogParserCrash(ILogger logger, string source, Exception error);

    [LoggerMessage(Level = LogLevel.Error, Message = "Source {Source}: reject ratio {RejectRatio:P} - format drift suspected, ingestion continues")]
    private static partial void LogFormatDrift(ILogger logger, string source, double rejectRatio);

    [LoggerMessage(Level = LogLevel.Information, Message = "Source {Source}: reject ratio back to {RejectRatio:P}, format is expected again")]
    private static partial void LogFormatDriftRecovered(ILogger logger, string source, double rejectRatio);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Source {Source}: graceful close of the connection failed")]
    private static partial void LogCloseFailed(ILogger logger, string source, Exception error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Source {Source}: releasing connection resources failed")]
    private static partial void LogDisposeFailed(ILogger logger, string source, Exception error);
}
