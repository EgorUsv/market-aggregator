using MarketAggregator.Application.Diagnostics;
using MarketAggregator.Application.Ingestion;
using MarketAggregator.Application.Parsing.Alpha;
using MarketAggregator.Application.Parsing.Gamma;
using MarketAggregator.Application.Services;
using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Model;
using MarketAggregator.Core.Options;
using MarketAggregator.Tests.Support;
using MarketAggregator.Tests.TestDoubles;
using Microsoft.Extensions.Logging.Abstractions;

namespace MarketAggregator.Tests.Ingestion;

public sealed class SourceWorkerFailureTests
{
    private static IngestionOptions Options(TimeSpan idleTimeout) => new()
    {
        ConnectTimeout = TimeSpan.FromSeconds(5),
        IdleTimeout = idleTimeout,
        StableSessionAfter = TimeSpan.FromHours(1),
        Reconnect = new ReconnectOptions
        {
            InitialDelay = TimeSpan.FromMilliseconds(20),
            MaxDelay = TimeSpan.FromMilliseconds(20),
            UseJitter = false,
        },
    };

    private static SourceWorker Worker(
        string format,
        IExchangeConnectionFactory factory,
        IQuoteParser parser,
        ITickConsumer consumer,
        RecordingStats stats,
        IngestionOptions options)
        => new(
            new SourceDescriptor(format, format, $"ws://{format}"),
            factory,
            parser,
            consumer,
            new SourceStatusRegistry(TimeProvider.System),
            stats,
            options,
            TimeSpan.FromSeconds(1),
            new FormatDriftDetector(new FormatDriftOptions(), TimeProvider.System),
            new LogThrottle(TimeProvider.System),
            TimeProvider.System,
            NullLogger.Instance);

    [Fact]
    public async Task Stalled_connection_is_detected_by_idle_timeout_and_replaced()
    {
        var factory = new FakeConnectionFactory(new ScriptedConnection(), new ScriptedConnection());
        var stats = new RecordingStats();
        var worker = Worker(
            "alpha",
            factory,
            new AlphaQuoteParser(new AlphaQuoteNormalizer()),
            new NullConsumer(),
            stats,
            Options(TimeSpan.FromMilliseconds(150)));

        using var cts = new CancellationTokenSource();
        var run = worker.RunAsync(cts.Token);

        await TestHelpers.WaitUntilAsync(() => factory.ConnectCount >= 2, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        cts.Cancel();
        await run;

        Assert.True(stats.Reconnects >= 1, $"expected a reconnect after the idle timeout, got {stats.Reconnects}");
    }

    [Fact]
    public async Task Quotes_of_a_frame_interrupted_by_shutdown_are_counted_not_lost()
    {
        using var cts = new CancellationTokenSource();
        var connection = new ScriptedConnection();
        connection.EnqueueText(
            """{"type":"trades","data":[{"ticker":"SOL/USD","last":"1","size":1,"ts":1780315200000000},{"ticker":"SOL/USD","last":"2","size":1,"ts":1780315200000001},{"ticker":"SOL/USD","last":"3","size":1,"ts":1780315200000002}]}""");

        var stats = new RecordingStats();
        var consumer = new StopAfterFirstConsumer(cts);
        var worker = Worker(
            "gamma",
            new FakeConnectionFactory(connection),
            new GammaQuoteParser(new GammaQuoteNormalizer()),
            consumer,
            stats,
            Options(TimeSpan.FromMinutes(5)));

        await worker.RunAsync(cts.Token);

        Assert.Equal(1, consumer.Consumed);
        Assert.Equal(2, stats.TicksDroppedBeforeBuffer);
        Assert.Equal(2, stats.TicksDropped);
    }

    private sealed class NullConsumer : ITickConsumer
    {
        public bool IsAccepting => true;

        public ValueTask<TickProcessOutcome> ConsumeAsync(Tick tick, CancellationToken ct)
            => ValueTask.FromResult(TickProcessOutcome.Accepted);
    }

    private sealed class StopAfterFirstConsumer(CancellationTokenSource stop) : ITickConsumer
    {
        public int Consumed { get; private set; }

        public bool IsAccepting => true;

        public ValueTask<TickProcessOutcome> ConsumeAsync(Tick tick, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();

            Consumed++;
            stop.Cancel();
            return ValueTask.FromResult(TickProcessOutcome.Accepted);
        }
    }
}
