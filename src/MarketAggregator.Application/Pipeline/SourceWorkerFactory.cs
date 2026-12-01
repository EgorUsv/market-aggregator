using MarketAggregator.Application.Diagnostics;
using MarketAggregator.Application.Ingestion;
using MarketAggregator.Application.Parsing;
using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Model;
using MarketAggregator.Core.Options;
using Microsoft.Extensions.Logging;

namespace MarketAggregator.Application.Pipeline;

public sealed class SourceWorkerFactory
{
    private readonly IQuoteParserRegistry _parsers;
    private readonly IExchangeConnectionFactory _connections;
    private readonly ITickConsumer _consumer;
    private readonly ISourceStatusRegistry _statuses;
    private readonly IPipelineStats _stats;
    private readonly LogThrottle _throttle;
    private readonly IngestionOptions _ingestion;
    private readonly FormatDriftOptions _drift;
    private readonly TimeSpan _sourceCloseTimeout;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<SourceWorker> _logger;

    public SourceWorkerFactory(
        IQuoteParserRegistry parsers,
        IExchangeConnectionFactory connections,
        ITickConsumer consumer,
        ISourceStatusRegistry statuses,
        IPipelineStats stats,
        LogThrottle throttle,
        AggregatorOptions options,
        TimeProvider timeProvider,
        ILogger<SourceWorker> logger)
    {
        _parsers = parsers;
        _connections = connections;
        _consumer = consumer;
        _statuses = statuses;
        _stats = stats;
        _throttle = throttle;
        _ingestion = options.Ingestion;
        _drift = options.FormatDrift;
        _sourceCloseTimeout = options.Shutdown.SourceCloseTimeout;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public SourceWorker Create(SourceDescriptor source)
        => new(
            source,
            _connections,
            _parsers.Resolve(source.Format),
            _consumer,
            _statuses,
            _stats,
            _ingestion,
            _sourceCloseTimeout,
            new FormatDriftDetector(_drift, _timeProvider),
            _throttle,
            _timeProvider,
            _logger);

    public static SourceDescriptor Describe(SourceOptions source)
        => new(source.Name.Trim(), source.Format.Trim(), source.Url.Trim());
}
