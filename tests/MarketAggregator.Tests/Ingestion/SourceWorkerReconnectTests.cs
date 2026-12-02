using MarketAggregator.Application.Diagnostics;
using MarketAggregator.Application.Ingestion;
using MarketAggregator.Application.Parsing.Alpha;
using MarketAggregator.Application.Services;
using MarketAggregator.Core.Model;
using MarketAggregator.Core.Options;
using MarketAggregator.Tests.TestDoubles;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace MarketAggregator.Tests.Ingestion;

public sealed class SourceWorkerReconnectTests
{
    private static readonly DateTimeOffset Base = DateTimeOffset.Parse("2026-06-01T12:00:00Z");

    private static IngestionOptions FastReconnect() => new()
    {
        ConnectTimeout = TimeSpan.FromSeconds(5),
        IdleTimeout = TimeSpan.FromMinutes(5),
        StableSessionAfter = TimeSpan.FromHours(1),
        Reconnect = new ReconnectOptions
        {
            InitialDelay = TimeSpan.FromMilliseconds(20),
            MaxDelay = TimeSpan.FromMilliseconds(20),
            UseJitter = false,
        },
    };

    [Fact]
    public async Task Reconnects_after_remote_close_and_keeps_consuming()
    {
        var first = new ScriptedConnection();
        first.Complete();

        var second = new ScriptedConnection();
        second.EnqueueText("""{"symbol":"BTC/USD","price":64250.15,"volume":1.0,"timestamp":"2026-06-01T12:00:00.100000Z"}""");
        second.EnqueueText("""{"symbol":"ETH/USD","price":3128.42,"volume":2.0,"timestamp":"2026-06-01T12:00:00.200000Z"}""");

        var factory = new FakeConnectionFactory(first, second);
        var consumer = new CountingConsumer(target: 2);
        var time = new FakeTimeProvider(Base);

        var worker = new SourceWorker(
            new SourceDescriptor("alpha", "alpha", "ws://alpha"),
            factory,
            new AlphaQuoteParser(new AlphaQuoteNormalizer()),
            consumer,
            new SourceStatusRegistry(time),
            new RecordingStats(),
            FastReconnect(),
            TimeSpan.FromSeconds(1),
            new FormatDriftDetector(new FormatDriftOptions(), time),
            new LogThrottle(time),
            time,
            NullLogger.Instance);

        using var cts = new CancellationTokenSource();
        var run = worker.RunAsync(cts.Token);

        var finished = await Task.WhenAny(consumer.AllSeen.Task, Task.Delay(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        Assert.Same(consumer.AllSeen.Task, finished);

        cts.Cancel();
        await run;

        Assert.True(factory.ConnectCount >= 2, $"expected at least one reconnect, got {factory.ConnectCount} connect(s)");
        Assert.Equal(2, consumer.Count);
    }

    private sealed class CountingConsumer(int target) : ITickConsumer
    {
        private int _count;

        public int Count => Volatile.Read(ref _count);

        public TaskCompletionSource<int> AllSeen { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool IsAccepting => true;

        public ValueTask<TickProcessOutcome> ConsumeAsync(Tick tick, CancellationToken ct)
        {
            if (Interlocked.Increment(ref _count) >= target)
            {
                AllSeen.TrySetResult(_count);
            }

            return ValueTask.FromResult(TickProcessOutcome.Accepted);
        }
    }
}
