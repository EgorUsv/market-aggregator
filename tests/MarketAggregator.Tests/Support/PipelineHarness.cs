using System.Globalization;
using MarketAggregator.Application.Buffering;
using MarketAggregator.Application.Diagnostics;
using MarketAggregator.Application.Parsing;
using MarketAggregator.Application.Parsing.Alpha;
using MarketAggregator.Application.Parsing.Beta;
using MarketAggregator.Application.Persistence;
using MarketAggregator.Application.Pipeline;
using MarketAggregator.Application.Services;
using MarketAggregator.Application.Validators;
using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Options;
using MarketAggregator.Infrastructure.Persistence;
using Microsoft.Extensions.Logging.Abstractions;

namespace MarketAggregator.Tests.Support;

public static class PipelineHarness
{
    public static AggregatorOptions Options(params string[] sources)
    {
        var options = new AggregatorOptions
        {
            Sources = [.. sources.Select(static s => new SourceOptions { Name = s, Format = s, Url = $"ws://{s}" })],
        };

        options.Writer.BatchSize = 1;
        options.Writer.Retry = new RetryOptions
        {
            BaseDelay = TimeSpan.FromMilliseconds(10),
            MaxDelay = TimeSpan.FromMilliseconds(20),
            UseJitter = false,
        };
        options.Ingestion.Reconnect = new ReconnectOptions
        {
            InitialDelay = TimeSpan.FromMilliseconds(20),
            MaxDelay = TimeSpan.FromMilliseconds(20),
            UseJitter = false,
        };
        options.Ingestion.StableSessionAfter = TimeSpan.FromHours(1);
        options.Ingestion.IdleTimeout = TimeSpan.FromMinutes(5);
        options.Ingestion.ConnectTimeout = TimeSpan.FromSeconds(5);
        options.Shutdown.DrainTimeout = TimeSpan.FromSeconds(10);
        return options;
    }

    public static AggregationPipeline Build(
        AggregatorOptions options,
        IExchangeConnectionFactory connections,
        ITickRepository repository,
        IPipelineStats stats)
    {
        var time = TimeProvider.System;
        var buffer = new TickBuffer(options, stats, NullLogger<TickBuffer>.Instance);
        var dedup = new DeduplicationService(options.Deduplication, time);
        var processor = new TickProcessor(new TickValidator(options.Validation, time), dedup, stats);
        var throttle = new LogThrottle(time);

        var parsers = new QuoteParserRegistry(
        [
            new AlphaQuoteParser(new AlphaQuoteNormalizer()),
            new BetaQuoteParser(new BetaQuoteNormalizer()),
        ]);

        var workers = new SourceWorkerFactory(
            parsers,
            connections,
            new TickAggregator(processor, buffer),
            new SourceStatusRegistry(time),
            stats,
            throttle,
            options,
            time,
            NullLogger<Application.Ingestion.SourceWorker>.Instance);

        var writer = new BatchWriter(
            buffer,
            repository,
            stats,
            new PostgresWriteErrorClassifier(),
            options.Writer,
            time,
            NullLogger<BatchWriter>.Instance,
            throttle);

        return new AggregationPipeline(
            workers,
            buffer,
            writer,
            dedup,
            new SourceStatusRegistry(time),
            stats,
            options,
            time,
            NullLogger<AggregationPipeline>.Instance);
    }

    public static string AlphaJson(DateTimeOffset timestamp, decimal price)
        => $$"""{"symbol":"BTC/USD","price":{{price.ToString(CultureInfo.InvariantCulture)}},"volume":1.0,"timestamp":"{{timestamp.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", CultureInfo.InvariantCulture)}}"}""";

    public static async Task StopWithinAsync(AggregationPipeline pipeline, TimeSpan timeout)
    {
        var stop = pipeline.StopAsync(CancellationToken.None);
        var completed = await Task.WhenAny(stop, Task.Delay(timeout));
        Assert.Same(stop, completed);
        await stop;
    }
}
