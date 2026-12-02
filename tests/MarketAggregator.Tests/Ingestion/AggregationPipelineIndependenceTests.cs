using System.Globalization;
using MarketAggregator.Application.Buffering;
using MarketAggregator.Application.Diagnostics;
using MarketAggregator.Application.Ingestion;
using MarketAggregator.Application.Parsing;
using MarketAggregator.Application.Parsing.Alpha;
using MarketAggregator.Application.Parsing.Beta;
using MarketAggregator.Application.Persistence;
using MarketAggregator.Application.Pipeline;
using MarketAggregator.Application.Services;
using MarketAggregator.Application.Validators;
using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Model;
using MarketAggregator.Core.Options;
using MarketAggregator.Tests.Support;
using MarketAggregator.Tests.TestDoubles;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace MarketAggregator.Tests.Ingestion;

public sealed class AggregationPipelineIndependenceTests
{
    [Fact]
    public async Task A_dropped_source_reconnects_without_stopping_or_losing_other_sources()
    {
        var time = TimeProvider.System;
        var now = time.GetUtcNow();

        var aggregator = new AggregatorOptions
        {
            Sources =
            [
                new SourceOptions { Name = "alpha", Format = "alpha", Url = "ws://alpha" },
                new SourceOptions { Name = "beta", Format = "beta", Url = "ws://beta" },
            ],
        };
        aggregator.Writer.BatchSize = 1;
        aggregator.Ingestion.Reconnect = new ReconnectOptions
        {
            InitialDelay = TimeSpan.FromMilliseconds(20),
            MaxDelay = TimeSpan.FromMilliseconds(20),
            UseJitter = false,
        };
        aggregator.Ingestion.StableSessionAfter = TimeSpan.FromHours(1);
        aggregator.Ingestion.IdleTimeout = TimeSpan.FromMinutes(5);
        aggregator.Ingestion.ConnectTimeout = TimeSpan.FromSeconds(5);

        var stats = new RecordingStats();
        var buffer = new TickBuffer(aggregator, stats, NullLogger<TickBuffer>.Instance);
        var dedup = new DeduplicationService(aggregator.Deduplication, time);
        var validator = new TickValidator(aggregator.Validation, time);
        var processor = new TickProcessor(validator, dedup, stats);
        var consumer = new TickAggregator(processor, buffer);
        var statuses = new SourceStatusRegistry(time);
        var throttle = new LogThrottle(time);

        var parsers = new QuoteParserRegistry(
        [
            new AlphaQuoteParser(new AlphaQuoteNormalizer()),
            new BetaQuoteParser(new BetaQuoteNormalizer()),
        ]);

        var alphaFirst = new ScriptedConnection();
        alphaFirst.EnqueueText(AlphaJson(now, 1m));
        alphaFirst.EnqueueText(AlphaJson(now, 2m));
        alphaFirst.Complete();

        var alphaSecond = new ScriptedConnection();
        alphaSecond.EnqueueText(AlphaJson(now, 3m));
        alphaSecond.EnqueueText(AlphaJson(now, 4m));

        var beta = new ScriptedConnection();
        beta.EnqueueText(BetaJson(now, 100m));
        beta.EnqueueText(BetaJson(now, 101m));
        beta.EnqueueText(BetaJson(now, 102m));
        beta.Complete();

        var factory = new ScriptedConnectionFactory()
            .Add("alpha", alphaFirst, alphaSecond)
            .Add("beta", beta);

        var repository = new CollectingTickRepository();

        var workerFactory = new SourceWorkerFactory(
            parsers,
            factory,
            consumer,
            statuses,
            stats,
            throttle,
            aggregator,
            time,
            NullLogger<SourceWorker>.Instance);

        var writer = new BatchWriter(
            buffer,
            repository,
            stats,
            Substitute.For<IWriteErrorClassifier>(),
            aggregator.Writer,
            time,
            NullLogger<BatchWriter>.Instance,
            throttle);

        var pipeline = new AggregationPipeline(
            workerFactory,
            buffer,
            writer,
            dedup,
            statuses,
            stats,
            aggregator,
            time,
            NullLogger<AggregationPipeline>.Instance);

        try
        {
            pipeline.Start();

            await TestHelpers.WaitUntilAsync(
                () => repository.Count >= 7,
                TimeSpan.FromSeconds(10),
                TestContext.Current.CancellationToken);

            var written = repository.Snapshot();
            var alphaPrices = Prices(written, "alpha");
            var betaPrices = Prices(written, "beta");

            Assert.Equal("1,2,3,4", alphaPrices);
            Assert.Equal("100,101,102", betaPrices);
            Assert.Equal(7, written.Count);

            Assert.True(factory.ConnectCount("alpha") >= 2, $"alpha connected {factory.ConnectCount("alpha")} time(s)");
        }
        finally
        {
            var stop = pipeline.StopAsync(CancellationToken.None);
            var completed = await Task.WhenAny(
                stop,
                Task.Delay(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken));

            Assert.Same(stop, completed);
            await stop;
        }
    }

    private static string Prices(IReadOnlyList<Tick> ticks, string source)
        => string.Join(
            ",",
            ticks.Where(t => t.Source == source)
                .Select(static t => t.Price.ToString(CultureInfo.InvariantCulture))
                .OrderBy(static p => decimal.Parse(p, CultureInfo.InvariantCulture)));

    private static string AlphaJson(DateTimeOffset now, decimal price)
        => $$"""{"symbol":"BTC/USD","price":{{price.ToString(CultureInfo.InvariantCulture)}},"volume":1.0,"timestamp":"{{Iso(now)}}"}""";

    private static string BetaJson(DateTimeOffset now, decimal price)
        => $$"""{"s":"ETH/USD","p":"{{price.ToString(CultureInfo.InvariantCulture)}}","q":"1.0","t":{{now.ToUnixTimeMilliseconds()}}}""";

    private static string Iso(DateTimeOffset value)
        => value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", CultureInfo.InvariantCulture);
}
