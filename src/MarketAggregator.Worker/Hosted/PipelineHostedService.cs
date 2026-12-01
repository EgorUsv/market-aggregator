using MarketAggregator.Application.Pipeline;
using MarketAggregator.Application.Services;
using MarketAggregator.Core.Abstractions;
using MarketAggregator.Infrastructure.Persistence;
using MarketAggregator.Worker.Observability;

namespace MarketAggregator.Worker.Hosted;

public sealed partial class PipelineHostedService : IHostedService
{
    private readonly AggregationPipeline _pipeline;
    private readonly SchemaInitializer _schema;
    private readonly DeduplicationService _dedup;
    private readonly IPipelineStats _stats;
    private readonly PulseReporter _pulse;
    private readonly ILogger<PipelineHostedService> _logger;

    public PipelineHostedService(
        AggregationPipeline pipeline,
        SchemaInitializer schema,
        DeduplicationService dedup,
        IPipelineStats stats,
        PulseReporter pulse,
        ILogger<PipelineHostedService> logger)
    {
        _pipeline = pipeline;
        _schema = schema;
        _dedup = dedup;
        _stats = stats;
        _pulse = pulse;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await _schema.InitializeAsync(cancellationToken);

        _pipeline.Start();
        LogPipelineStarted(_logger, _pipeline.SourceCount);
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await _pipeline.StopAsync(cancellationToken);

        _stats.SetDedupCounts(_dedup.Entries, _dedup.OverflowCount);
        var final = _pulse.Capture(_pipeline.Stats).Line;
        LogFinalPulse(_logger, final);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Pipeline started, sources: {Sources}")]
    private static partial void LogPipelineStarted(ILogger logger, int sources);

    [LoggerMessage(Level = LogLevel.Information, Message = "{Pulse}")]
    private static partial void LogFinalPulse(ILogger logger, string pulse);
}
