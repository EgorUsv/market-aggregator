using MarketAggregator.Application.Parsing;
using MarketAggregator.Core.Options;
using MarketAggregator.Infrastructure.Persistence;
using MarketAggregator.Worker.Hosted;
using MarketAggregator.Worker.Observability;
using Microsoft.Extensions.Options;

namespace MarketAggregator.Worker.Composition;

public static class WorkerSetup
{
    public const string PostgresSection = "Postgres";

    private static readonly TimeSpan ShutdownMargin = TimeSpan.FromSeconds(5);

    public static IServiceCollection AddMarketAggregatorWorker(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<AggregatorOptions>(configuration.GetSection(AggregatorOptions.SectionName));
        services.Configure<PostgresOptions>(configuration.GetSection(PostgresSection));
        services.Configure<TelemetryOptions>(configuration.GetSection(TelemetryOptions.SectionName));

        services.AddSingleton(sp => sp.GetRequiredService<IOptions<TelemetryOptions>>().Value);
        services.AddSingleton<PulseReporter>();
        services.AddHostedService<PipelineTelemetryService>();
        services.AddHostedService<PipelineHostedService>();

        services.AddOptions<HostOptions>()
            .Configure<AggregatorOptions>(static (host, aggregator) =>
                host.ShutdownTimeout = BuildShutdownTimeout(aggregator));

        return services;
    }

    public static TimeSpan BuildShutdownTimeout(AggregatorOptions options)
        => options.Shutdown.SourceCloseTimeout
           + TimeSpan.FromSeconds(3)
           + TimeSpan.FromSeconds(5)
           + options.Shutdown.DrainTimeout
           + TimeSpan.FromSeconds(1)
           + ShutdownMargin;

    public static void ValidateOptions(IServiceProvider services)
    {
        var aggregator = services.GetRequiredService<IOptions<AggregatorOptions>>().Value;
        var postgres = services.GetRequiredService<IOptions<PostgresOptions>>().Value;
        var telemetry = services.GetRequiredService<TelemetryOptions>();

        var errors = new List<string>();
        errors.AddRange(aggregator.Validate());
        errors.AddRange(postgres.Validate(PostgresSection));
        errors.AddRange(telemetry.Validate(TelemetryOptions.SectionName));

        var parsers = services.GetRequiredService<IQuoteParserRegistry>();
        foreach (var source in aggregator.Sources)
        {
            if (!parsers.TryGet(source.Format, out _))
            {
                errors.Add($"{AggregatorOptions.SectionName}: source {source.Name} uses unknown format '{source.Format}'.");
            }
        }

        var budget = BuildShutdownTimeout(aggregator);
        var host = services.GetRequiredService<IOptions<HostOptions>>().Value;

        if (host.ShutdownTimeout < budget)
        {
            errors.Add($"HostOptions.ShutdownTimeout ({host.ShutdownTimeout}) is less than the pipeline shutdown budget ({budget}).");
        }

        if (errors.Count > 0)
        {
            throw new OptionsValidationException(AggregatorOptions.SectionName, typeof(AggregatorOptions), errors);
        }
    }
}
