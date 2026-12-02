using System.Threading.Channels;
using MarketAggregator.Application.Buffering;
using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Model;
using MarketAggregator.Core.Options;
using MarketAggregator.Tests.TestDoubles;
using Microsoft.Extensions.Logging.Abstractions;

namespace MarketAggregator.Tests.Buffering;

public sealed class OverflowStrategyTests
{
    private const int Capacity = 3;

    private static Channel<int> FullChannel()
    {
        var channel = Channel.CreateBounded<int>(new BoundedChannelOptions(Capacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleWriter = true,
            SingleReader = false,
        });

        for (var i = 1; i <= Capacity; i++)
        {
            Assert.True(channel.Writer.TryWrite(i));
        }

        return channel;
    }

    private static List<int> Drain(Channel<int> channel)
    {
        var items = new List<int>();
        while (channel.Reader.TryRead(out var item))
        {
            items.Add(item);
        }

        return items;
    }

    [Fact]
    public async Task Full_channel_evicts_exactly_the_oldest_item()
    {
        var channel = FullChannel();
        var strategy = OverflowStrategies.Create<int>(static () => false);

        var decision = await strategy.OfferAsync(channel.Writer, channel.Reader, 4, CancellationToken.None);

        Assert.Equal(OverflowDecision.DroppedOldest, decision);
        Assert.Equal([2, 3, 4], Drain(channel));
    }

    [Fact]
    public async Task Closed_full_channel_keeps_every_buffered_item_for_the_drain()
    {
        var closed = false;
        var channel = FullChannel();
        closed = true;
        channel.Writer.Complete();
        var strategy = OverflowStrategies.Create<int>(() => closed);

        var decision = await strategy.OfferAsync(channel.Writer, channel.Reader, 4, CancellationToken.None);

        Assert.Equal(OverflowDecision.Closed, decision);
        Assert.Equal([1, 2, 3], Drain(channel));
    }

    [Fact]
    public async Task Channel_closed_without_the_flag_loses_at_most_one_item_and_reports_it()
    {
        var channel = FullChannel();
        channel.Writer.Complete();
        var strategy = OverflowStrategies.Create<int>(static () => false);

        var decision = await strategy.OfferAsync(channel.Writer, channel.Reader, 4, CancellationToken.None);

        Assert.Equal(OverflowDecision.ClosedAfterEviction, decision);
        Assert.Equal([2, 3], Drain(channel));
    }

    [Fact]
    public async Task Tick_buffer_overflow_keeps_the_newest_ticks_and_accounts_every_eviction()
    {
        var options = new AggregatorOptions
        {
            Sources = [new SourceOptions { Name = "alpha", Format = "alpha", Url = "ws://alpha" }],
            Buffer = { Capacity = Capacity },
        };
        var stats = new RecordingStats();
        var buffer = new TickBuffer(options, stats, NullLogger<TickBuffer>.Instance);

        for (var n = 1; n <= 5; n++)
        {
            Assert.True(await buffer.OfferAsync(Tick(n), CancellationToken.None));
        }

        Assert.Equal(Capacity, buffer.Depth);
        Assert.Equal(5, stats.TicksBuffered);
        Assert.Equal(2, stats.TicksDropped);
        Assert.Equal(0, stats.TicksDroppedBeforeBuffer);
        Assert.Equal(0, stats.Snapshot().Unaccounted);

        var prices = new List<decimal>();
        while (buffer.TryRead(out var tick))
        {
            prices.Add(tick.Price);
        }

        Assert.Equal([3m, 4m, 5m], prices);
    }

    [Fact]
    public async Task Tick_buffer_rejects_offers_after_complete_without_touching_buffered_ticks()
    {
        var options = new AggregatorOptions
        {
            Sources = [new SourceOptions { Name = "alpha", Format = "alpha", Url = "ws://alpha" }],
            Buffer = { Capacity = Capacity },
        };
        var stats = new RecordingStats();
        var buffer = new TickBuffer(options, stats, NullLogger<TickBuffer>.Instance);

        for (var n = 1; n <= Capacity; n++)
        {
            await buffer.OfferAsync(Tick(n), CancellationToken.None);
        }

        buffer.Complete();

        Assert.False(await buffer.OfferAsync(Tick(99), CancellationToken.None));
        Assert.Equal(Capacity, buffer.Depth);
        Assert.Equal(1, stats.TicksDroppedBeforeBuffer);
    }

    [Fact]
    public async Task Tick_from_an_unknown_source_is_counted_and_not_buffered()
    {
        var options = new AggregatorOptions
        {
            Sources = [new SourceOptions { Name = "alpha", Format = "alpha", Url = "ws://alpha" }],
        };
        var stats = new RecordingStats();
        var buffer = new TickBuffer(options, stats, NullLogger<TickBuffer>.Instance);

        Assert.False(await buffer.OfferAsync(Tick(1) with { Source = "nowhere" }, CancellationToken.None));
        Assert.Equal(0, buffer.Depth);
        Assert.Equal(1, stats.TicksDroppedBeforeBuffer);
    }

    private static Tick Tick(int n) => new()
    {
        Source = "alpha",
        Ticker = "BTC/USD",
        Price = n,
        Volume = 1m,
        Timestamp = DateTimeOffset.Parse("2026-06-01T12:00:00Z").AddMilliseconds(n),
        ReceivedAt = DateTimeOffset.Parse("2026-06-01T12:00:00Z"),
    };
}
