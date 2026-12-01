using MarketAggregator.Application.Buffering;
using MarketAggregator.Application.Diagnostics;
using MarketAggregator.Application.Ingestion;
using MarketAggregator.Application.Parsing;
using MarketAggregator.Application.Persistence;
using MarketAggregator.Application.Pipeline;
using MarketAggregator.Application.Services;
using MarketAggregator.Application.Validators;
using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace MarketAggregator.Application;

public static class ApplicationModule
{
    public static IServiceCollection AddMarketAggregatorApplication(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);

        services.TryAddSingleton(sp => sp.GetRequiredService<IOptions<AggregatorOptions>>().Value);
        AddSection(services, static o => o.Ingestion);
        AddSection(services, static o => o.Validation);
        AddSection(services, static o => o.FormatDrift);
        AddSection(services, static o => o.Deduplication);
        AddSection(services, static o => o.Writer);
        AddSection(services, static o => o.Writer.Retry);
        AddSection(services, static o => o.Writer.CircuitBreaker);
        AddSection(services, static o => o.Shutdown);

        services.AddSingleton(sp => new LogThrottle(sp.GetRequiredService<TimeProvider>(), ThrottleInterval));

        services.AddSingleton<TickValidator>();
        services.AddSingleton<DeduplicationService>();
        services.AddSingleton<TickProcessor>();
        services.AddSingleton<TickBuffer>();

        services.TryAddSingleton<ISourceStatusRegistry, SourceStatusRegistry>();
        services.TryAddSingleton<IQuoteParserRegistry, QuoteParserRegistry>();
        services.AddSingleton<TickAggregator>();
        services.TryAddSingleton<ITickConsumer>(static sp => sp.GetRequiredService<TickAggregator>());

        services.AddSingleton<BatchWriter>();
        services.AddSingleton<SourceWorkerFactory>();
        services.AddSingleton<AggregationPipeline>();

        return services;
    }

    private static TimeSpan ThrottleInterval => TimeSpan.FromSeconds(10);

    private static void AddSection<TSection>(
        IServiceCollection services,
        Func<AggregatorOptions, TSection> selector)
        where TSection : class
        => services.TryAddSingleton(sp => selector(sp.GetRequiredService<AggregatorOptions>()));
}
