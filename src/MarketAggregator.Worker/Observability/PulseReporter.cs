using MarketAggregator.Application.Pipeline;
using MarketAggregator.Core.Model;

namespace MarketAggregator.Worker.Observability;

public sealed class PulseReporter
{
    private static readonly TimeSpan MinWindow = TimeSpan.FromSeconds(1);

    private readonly AggregationPipeline _pipeline;
    private readonly TimeProvider _timeProvider;
    private readonly Lock _gate = new();

    private long _lastTicks;
    private long _rate;
    private DateTimeOffset _lastSample;

    public PulseReporter(AggregationPipeline pipeline, TimeProvider timeProvider)
    {
        _pipeline = pipeline;
        _timeProvider = timeProvider;
        _lastSample = timeProvider.GetUtcNow();
    }

    public PulseReport Capture() => Capture(_pipeline.Stats);

    public PulseReport Capture(PipelineStatsSnapshot stats)
    {
        var now = _timeProvider.GetUtcNow();
        var statuses = _pipeline.SourceStatuses;
        var queues = new PulseQueueStatus[stats.Buffers.Count];

        for (var i = 0; i < queues.Length; i++)
        {
            var buffer = stats.Buffers[i];
            queues[i] = new PulseQueueStatus(buffer.Source, StatusOf(buffer.Source, statuses), buffer.Depth, buffer.Capacity);
        }

        return new PulseReport(
            now,
            SampleRate(stats.TicksExtracted, now),
            queues,
            stats.TicksWritten,
            stats.DuplicatesInMemory + stats.DuplicatesInDatabase,
            stats.TicksDropped + stats.TicksPoisoned,
            stats.MessagesRejected + stats.TicksRejected,
            Database(stats.DbCircuitState),
            stats.Reconnects,
            stats.WriteRetries);
    }

    private long SampleRate(long extracted, DateTimeOffset now)
    {
        lock (_gate)
        {
            var elapsed = now - _lastSample;

            if (elapsed < MinWindow)
            {
                return _rate;
            }

            _rate = Math.Max(0, (long)Math.Round((extracted - _lastTicks) / elapsed.TotalSeconds));
            _lastTicks = extracted;
            _lastSample = now;
            return _rate;
        }
    }

    private static string Database(DbCircuitState state) => state switch
    {
        DbCircuitState.Open => "Open",
        DbCircuitState.HalfOpen => "Half-open",
        _ => "Closed",
    };

    private static string StatusOf(string source, IReadOnlyList<SourceStatus> statuses)
    {
        foreach (var status in statuses)
        {
            if (!string.Equals(status.Name, source, StringComparison.Ordinal))
            {
                continue;
            }

            return status.State switch
            {
                SourceState.Connected => "connected",
                SourceState.Connecting => "connecting",
                SourceState.BackingOff => "backing_off",
                SourceState.FormatDrift => "format_drift",
                _ => "stopped",
            };
        }

        return "unknown";
    }
}
