using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Options;
using MarketAggregator.Infrastructure.Monitoring;
using MarketAggregator.Infrastructure.Persistence;
using MarketAggregator.Infrastructure.Transport;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Npgsql;

namespace MarketAggregator.Infrastructure;

public static class InfrastructureModule
{
    public static IServiceCollection AddMarketAggregatorInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddOptions();

        services.TryAddSingleton(TimeProvider.System);

        services.TryAddSingleton(static sp => sp.GetRequiredService<IOptions<AggregatorOptions>>().Value);
        services.TryAddSingleton(static sp => sp.GetRequiredService<AggregatorOptions>().Ingestion);
        services.TryAddSingleton(static sp => sp.GetRequiredService<IOptions<PostgresOptions>>().Value);
        services.AddSingleton<IExchangeConnectionFactory, WebSocketExchangeConnectionFactory>();

        services.AddSingleton(static sp => sp.GetRequiredService<PostgresOptions>().BuildDataSource());
        services.AddSingleton<IWriteErrorClassifier, PostgresWriteErrorClassifier>();
        services.AddSingleton<ITickRepository, TickRepository>();
        services.AddSingleton<SchemaInitializer>();

        services.AddSingleton<IPipelineStats, PipelineStats>();

        return services;
    }
}
