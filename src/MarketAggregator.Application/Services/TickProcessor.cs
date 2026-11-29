using System.Threading;
using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Model;
using MarketAggregator.Application.Validators;

namespace MarketAggregator.Application.Services;

public sealed class TickProcessor
{
    private readonly DeduplicationService<TickDeduplicationKey> _deduplicator;
    private readonly IBackpressureMonitor _monitor;

    public TickProcessor(DeduplicationService<TickDeduplicationKey> deduplicator, IBackpressureMonitor monitor)
    {
        _deduplicator = deduplicator;
        _monitor = monitor;
    }

    public bool Process(Tick tick, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        if (!TickValidator.TryValidate(tick, out _))
        {
            _monitor.OnItemRejected("validator", BackpressureReason.ValidationFailed);
            return false;
        }

        var dedupKey = new TickDeduplicationKey(tick.Source, tick.Ticker, tick.Timestamp);
        if (!_deduplicator.TryAdd(dedupKey))
        {
            _monitor.OnItemRejected("deduplicator", BackpressureReason.Duplicate);
            return false;
        }

        return true;
    }
}
