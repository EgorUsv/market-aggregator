using MarketAggregator.Application.Diagnostics;
using MarketAggregator.Application.Pipeline;
using MarketAggregator.Application.Services;
using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Model;
using MarketAggregator.Worker.Composition;
using MarketAggregator.Worker.Observability;

namespace MarketAggregator.Worker.Hosted;

public sealed partial class PipelineTelemetryService : BackgroundService
{
    private readonly AggregationPipeline _pipeline;
    private readonly DeduplicationService _dedup;
    private readonly IPipelineStats _stats;
    private readonly PulseReporter _pulse;
    private readonly LogThrottle _throttle;
    private readonly TelemetryOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<PipelineTelemetryService> _logger;
    private readonly AccountingMonitor _accounting = new();

    public PipelineTelemetryService(
        AggregationPipeline pipeline,
        DeduplicationService dedup,
        IPipelineStats stats,
        PulseReporter pulse,
        LogThrottle throttle,
        TelemetryOptions options,
        TimeProvider timeProvider,
        ILogger<PipelineTelemetryService> logger)
    {
        _pipeline = pipeline;
        _dedup = dedup;
        _stats = stats;
        _pulse = pulse;
        _throttle = throttle;
        _options = options;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_options.StatsInterval, _timeProvider);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                Publish();
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private void Publish()
    {
        _stats.SetDedupCounts(_dedup.Entries, _dedup.OverflowCount);

        var snapshot = _pipeline.Stats;
        var pulse = _pulse.Capture(snapshot).Line;

        LogPulse(_logger, pulse);
        CheckAccounting(snapshot);
    }

    private void CheckAccounting(PipelineStatsSnapshot snapshot)
    {
        if (_accounting.Observe(snapshot) is not { } delta)
        {
            return;
        }

        var decision = _throttle.Decide("accounting");

        if (decision.ShouldLog)
        {
            LogUnaccounted(_logger, delta, decision.SuppressedSinceLast, snapshot);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "{Pulse}")]
    private static partial void LogPulse(ILogger logger, string pulse);

    [LoggerMessage(Level = LogLevel.Error, Message = "Accounting invariant violated: {Delta} ticks unaccounted while the pipeline is idle (suppressed similar: {Suppressed}). {Snapshot}")]
    private static partial void LogUnaccounted(ILogger logger, long delta, long suppressed, PipelineStatsSnapshot snapshot);
}
