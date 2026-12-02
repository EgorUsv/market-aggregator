using System.Threading.Channels;

namespace MarketAggregator.Core.Abstractions;

public enum OverflowDecision
{
    Accepted,

    DroppedOldest,

    Closed,

    ClosedAfterEviction,
}

public interface IOverflowStrategy<T>
{
    string Name { get; }

    ValueTask<OverflowDecision> OfferAsync(
        ChannelWriter<T> writer,
        ChannelReader<T> reader,
        T item,
        CancellationToken ct);
}
