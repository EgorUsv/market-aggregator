using MarketAggregator.Core.Abstractions;
using MarketAggregator.Infrastructure.Monitoring;
using MarketAggregator.Infrastructure.Overflow;
using MarketAggregator.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace MarketAggregator.Infrastructure;

public static class InfrastructureModule
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString)
    {
        services.AddSingleton<ITickRepository>(_ => new TickRepository(connectionString));
        services.AddSingleton<IBackpressureMonitor>(_ => new BackpressureMonitor());
        services.AddSingleton(typeof(IOverflowStrategy<>), typeof(DropCountingOverflowStrategy<>));
        return services;
    }
}