using MarketAggregator.Application;
using MarketAggregator.Application.Parsing;
using MarketAggregator.Infrastructure;
using MarketAggregator.Worker.Composition;
using MarketAggregator.Worker.Observability;
using Microsoft.Extensions.Options;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddMarketAggregatorParsing();
builder.Services.AddMarketAggregatorApplication();
builder.Services.AddMarketAggregatorInfrastructure();
builder.Services.AddMarketAggregatorWorker(builder.Configuration);
builder.Services.AddOpenApi();

var app = builder.Build();

try
{
    WorkerSetup.ValidateOptions(app.Services);
}
catch (OptionsValidationException error)
{
    foreach (var failure in error.Failures)
    {
        StartupLogs.LogConfigurationFailure(app.Logger, failure);
    }

    StartupLogs.LogStartupAbandoned(app.Logger);
    return 1;
}

app.MapOpenApi();
app.MapScalarApiReference();
app.MapStatsEndpoints();

try
{
    await app.RunAsync();
    return 0;
}
catch (Exception error)
{
    StartupLogs.LogHostFaulted(app.Logger, error);
    return 1;
}
