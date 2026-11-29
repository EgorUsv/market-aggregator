using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MarketAggregator.Worker.Services;

public sealed partial class Worker : BackgroundService
{
    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Worker is stopping")]
    private static partial void LogWorkerStopping(ILogger logger);

    private readonly ILogger<Worker> _logger;

    public Worker(ILogger<Worker> logger)
    {
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(Timeout.Infinite, stoppingToken);
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        LogWorkerStopping(_logger);
        await base.StopAsync(cancellationToken);
    }
}
