using MarketAggregator.Application.Buffering;
using MarketAggregator.Application.Ingestion;
using MarketAggregator.Application.Persistence;
using MarketAggregator.Application.Services;
using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Model;
using MarketAggregator.Core.Options;
using Microsoft.Extensions.Logging;
using Polly;
using Polly.Retry;

namespace MarketAggregator.Application.Pipeline;

public sealed partial class AggregationPipeline : IDisposable
{
    private readonly SourceWorkerFactory _workerFactory;
    private readonly TickBuffer _buffer;
    private readonly BatchWriter _writer;
    private readonly DeduplicationService _dedup;
    private readonly ISourceStatusRegistry _statuses;
    private readonly IPipelineStats _stats;
    private readonly ReconnectOptions _reconnect;
    private readonly ShutdownOptions _shutdown;
    private readonly IReadOnlyList<SourceDescriptor> _sources;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<AggregationPipeline> _logger;

    private CancellationTokenSource? _sourcesCts;
    private CancellationTokenSource? _loopsCts;
    private CancellationTokenSource? _drainCts;
    private ITimer? _drainTimer;
    private Task[] _sourceTasks = [];
    private Task[] _loopTasks = [];
    private Task? _writerTask;
    private int _running;

    public AggregationPipeline(
        SourceWorkerFactory workerFactory,
        TickBuffer buffer,
        BatchWriter writer,
        DeduplicationService dedup,
        ISourceStatusRegistry statuses,
        IPipelineStats stats,
        AggregatorOptions options,
        TimeProvider timeProvider,
        ILogger<AggregationPipeline> logger)
    {
        _workerFactory = workerFactory;
        _buffer = buffer;
        _writer = writer;
        _dedup = dedup;
        _statuses = statuses;
        _stats = stats;
        _reconnect = options.Ingestion.Reconnect;
        _shutdown = options.Shutdown;
        _sources = [.. options.Sources.Select(static s => SourceWorkerFactory.Describe(s))];
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public int SourceCount => _sources.Count;

    public IReadOnlyList<SourceStatus> SourceStatuses => _statuses.Snapshot();

    public IReadOnlyList<BufferStatus> Buffers => _buffer.Snapshot();

    public PipelineStatsSnapshot Stats => _stats.Snapshot() with { Buffers = Buffers, BufferDepth = _buffer.Depth };

    public void Start()
    {
        if (Interlocked.Exchange(ref _running, 1) == 1)
        {
            throw new InvalidOperationException("Pipeline is already running.");
        }

        _sourcesCts = new CancellationTokenSource();
        _loopsCts = new CancellationTokenSource();
        _drainCts = new CancellationTokenSource();

        var sourceToken = _sourcesCts.Token;
        var loopToken = _loopsCts.Token;

        _sourceTasks = [.. _sources.Select(source => Guarded($"source {source.Name}", RunSourceAsync(source, sourceToken)))];

        _loopTasks = [Guarded("dedup cleanup", Supervise("dedup cleanup", _dedup.RunCleanupAsync, loopToken))];
        _writerTask = Guarded("writer", Supervise("writer", _writer.RunAsync, _drainCts.Token));

        LogStarted(_logger, _sources.Count, _buffer.Capacity);
    }

    public async Task StopAsync(CancellationToken stoppingToken)
    {
        if (Interlocked.Exchange(ref _running, 0) == 0)
        {
            return;
        }

        try
        {
            LogStopping(_logger, _buffer.Depth, Stats);

            _sourcesCts!.Cancel();
            await AwaitWithin(_sourceTasks, _shutdown.SourceCloseTimeout + TimeSpan.FromSeconds(3), "sources", stoppingToken);

            _loopsCts!.Cancel();
            await AwaitWithin(_loopTasks, TimeSpan.FromSeconds(5), "background loops", stoppingToken);

            _buffer.Complete();

            _drainTimer = _timeProvider.CreateTimer(CancelDrain, _drainCts, _shutdown.DrainTimeout, Timeout.InfiniteTimeSpan);
            await AwaitWithin([_writerTask!], _shutdown.DrainTimeout + TimeSpan.FromSeconds(1), "writer", stoppingToken);

            if (_writerTask!.IsCompleted)
            {
                _writer.AccountUnwritten();
            }

            LogStopped(_logger);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            LogStopInterrupted(_logger, Stats);
        }
        finally
        {
            DisposeSharedState();
        }
    }

    public void Dispose()
    {
        DisposeSharedState();
    }

    private async Task RunSourceAsync(SourceDescriptor source, CancellationToken ct)
        => await BuildWorkerRestart(source).ExecuteAsync(
            async token => await _workerFactory.Create(source).RunAsync(token),
            ct);

    private ResiliencePipeline BuildWorkerRestart(SourceDescriptor source)
        => BuildRestart(args => OnWorkerCrashed(source, args));

    private async Task Supervise(string component, Func<CancellationToken, Task> body, CancellationToken ct)
        => await BuildRestart(args => OnComponentCrashed(component, args)).ExecuteAsync(
            async token => await body(token),
            ct);

    private ResiliencePipeline BuildRestart(Func<OnRetryArguments<object>, ValueTask> onRetry)
        => new ResiliencePipelineBuilder { TimeProvider = _timeProvider }
            .AddRetry(new RetryStrategyOptions
            {
                ShouldHandle = new PredicateBuilder().Handle<Exception>(static ex => ex is not OperationCanceledException),
                BackoffType = DelayBackoffType.Exponential,
                Delay = _reconnect.InitialDelay,
                MaxDelay = _reconnect.MaxDelay,
                MaxRetryAttempts = int.MaxValue,
                UseJitter = _reconnect.UseJitter,
                OnRetry = onRetry,
            })
            .Build();

    private ValueTask OnComponentCrashed(string component, OnRetryArguments<object> args)
    {
        if (args.Outcome.Exception is { } error)
        {
            LogComponentRestarting(_logger, component, args.AttemptNumber + 1, args.RetryDelay.TotalMilliseconds, error);
        }

        return default;
    }

    private ValueTask OnWorkerCrashed(SourceDescriptor source, OnRetryArguments<object> args)
    {
        if (args.Outcome.Exception is not { } error)
        {
            return default;
        }

        var attempt = args.AttemptNumber + 1;
        _statuses.Update(source, SourceState.BackingOff, $"worker crashed, restarting, attempt {attempt}");
        LogWorkerCrashed(_logger, source.Name, attempt, error);

        return default;
    }

    private async Task AwaitWithin(IReadOnlyList<Task> tasks, TimeSpan budget, string component, CancellationToken stoppingToken)
    {
        var all = Task.WhenAll(tasks);
        var deadline = Task.Delay(budget, _timeProvider, stoppingToken);
        var finished = await Task.WhenAny(all, deadline);

        if (finished == all)
        {
            await all;
            return;
        }

        var pending = tasks.Count(static t => !t.IsCompleted);
        LogShutdownBudgetExceeded(_logger, component, budget.TotalSeconds, pending);
    }

    private void DisposeSharedState()
    {
        _drainTimer?.Dispose();
        _drainTimer = null;
        _drainCts?.Dispose();
        _drainCts = null;
        _loopsCts?.Dispose();
        _loopsCts = null;
        _sourcesCts?.Dispose();
        _sourcesCts = null;
    }

    private async Task Guarded(string component, Task body)
    {
        try
        {
            await body;
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            LogComponentFaulted(_logger, component, ex);
        }
    }

    private static void CancelDrain(object? state) => ((CancellationTokenSource)state!).Cancel();

    [LoggerMessage(Level = LogLevel.Information, Message = "Pipeline started: {Sources} sources, buffer capacity {Capacity}")]
    private static partial void LogStarted(ILogger logger, int sources, int capacity);

    [LoggerMessage(Level = LogLevel.Information, Message = "Shutdown: {Depth} ticks still buffered. {Stats}")]
    private static partial void LogStopping(ILogger logger, int depth, PipelineStatsSnapshot stats);

    [LoggerMessage(Level = LogLevel.Information, Message = "Pipeline stopped")]
    private static partial void LogStopped(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Shutdown aborted by the host timeout. {Stats}")]
    private static partial void LogStopInterrupted(ILogger logger, PipelineStatsSnapshot stats);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Component}: shutdown budget {Budget}s expired, {Pending} tasks still pending")]
    private static partial void LogShutdownBudgetExceeded(ILogger logger, string component, double budget, int pending);

    [LoggerMessage(Level = LogLevel.Critical, Message = "Source worker {Source} crashed, restarting, attempt {Attempt}")]
    private static partial void LogWorkerCrashed(ILogger logger, string source, int attempt, Exception error);

    [LoggerMessage(Level = LogLevel.Critical, Message = "Background component {Component} crashed, restarting (attempt {Attempt}) in {DelayMs} ms")]
    private static partial void LogComponentRestarting(ILogger logger, string component, int attempt, double delayMs, Exception error);

    [LoggerMessage(Level = LogLevel.Critical, Message = "Background component {Component} crashed")]
    private static partial void LogComponentFaulted(ILogger logger, string component, Exception error);
}
