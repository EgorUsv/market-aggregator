namespace MarketAggregator.Worker.Observability;

internal static partial class StartupLogs
{
    [LoggerMessage(Level = LogLevel.Error, Message = "Configuration rejected: {Failure}")]
    public static partial void LogConfigurationFailure(ILogger logger, string failure);

    [LoggerMessage(Level = LogLevel.Error, Message = "Startup aborted: configuration failed validation")]
    public static partial void LogStartupAbandoned(ILogger logger);

    [LoggerMessage(Level = LogLevel.Critical, Message = "Host terminated unexpectedly")]
    public static partial void LogHostFaulted(ILogger logger, Exception error);
}
