using MarketAggregator.Application.Validators;
using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Model;

namespace MarketAggregator.Application.Services;

public enum TickProcessOutcome
{
    Accepted,
    Rejected,
    Duplicate,
    Dropped,
}

public readonly record struct TickProcessingResult(TickProcessOutcome Outcome, RejectReason Reason, Tick Tick);

public sealed class TickProcessor
{
    private readonly TickValidator _validator;
    private readonly DeduplicationService _deduplicator;
    private readonly IPipelineStats _stats;

    public TickProcessor(TickValidator validator, DeduplicationService deduplicator, IPipelineStats stats)
    {
        _validator = validator;
        _deduplicator = deduplicator;
        _stats = stats;
    }

    public TickProcessingResult Process(Tick tick, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        if (!_validator.TryValidate(tick, out var reason))
        {
            _stats.TickRejected(tick.Source, reason);
            return new TickProcessingResult(TickProcessOutcome.Rejected, reason, tick);
        }

        var key = TickDeduplicationKey.From(tick);
        var dedup = _deduplicator.TryAdd(key);

        if (dedup == DeduplicationService.Outcome.Duplicate)
        {
            _stats.DuplicateInMemory(tick.Source);
            return new TickProcessingResult(TickProcessOutcome.Duplicate, RejectReason.None, tick);
        }

        var processed = tick with { Id = TickId.Compute(key) };
        return new TickProcessingResult(TickProcessOutcome.Accepted, RejectReason.None, processed);
    }
}
