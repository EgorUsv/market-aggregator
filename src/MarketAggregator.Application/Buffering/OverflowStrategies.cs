using System.Threading.Channels;
using MarketAggregator.Core.Abstractions;

namespace MarketAggregator.Application.Buffering;

public static class OverflowStrategies
{
    public static IOverflowStrategy<T> Create<T>() => new DropOldestOverflowStrategy<T>();
}

internal sealed class DropOldestOverflowStrategy<T> : IOverflowStrategy<T>
{
    public string Name => "DropOldest";

    public ValueTask<OverflowDecision> OfferAsync(
        ChannelWriter<T> writer,
        ChannelReader<T> reader,
        T item,
        CancellationToken ct)
    {
        var evicted = false;

        while (true)
        {
            if (writer.TryWrite(item))
            {
                return ValueTask.FromResult(evicted ? OverflowDecision.DroppedOldest : OverflowDecision.Accepted);
            }

            if (!reader.TryRead(out _))
            {
                return ValueTask.FromResult(writer.TryWrite(item)
                    ? (evicted ? OverflowDecision.DroppedOldest : OverflowDecision.Accepted)
                    : OverflowDecision.DroppedNewest);
            }

            evicted = true;
        }
    }
}
