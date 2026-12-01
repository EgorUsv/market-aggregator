using MarketAggregator.Application.Buffering;
using MarketAggregator.Application.Ingestion;
using MarketAggregator.Application.Services;
using MarketAggregator.Core.Model;

namespace MarketAggregator.Application.Pipeline;

public sealed class TickAggregator : ITickConsumer
{
    private readonly TickProcessor _processor;
    private readonly TickBuffer _buffer;

    public TickAggregator(TickProcessor processor, TickBuffer buffer)
    {
        _processor = processor;
        _buffer = buffer;
    }

    public bool IsAccepting => !_buffer.IsClosed;

    public async ValueTask<TickProcessOutcome> ConsumeAsync(Tick tick, CancellationToken ct)
    {
        var result = _processor.Process(tick, ct);

        if (result.Outcome != TickProcessOutcome.Accepted)
        {
            return result.Outcome;
        }

        return await _buffer.OfferAsync(result.Tick, ct)
            ? TickProcessOutcome.Accepted
            : TickProcessOutcome.Dropped;
    }
}
