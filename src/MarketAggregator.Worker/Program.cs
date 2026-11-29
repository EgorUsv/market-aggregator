using MarketAggregator.Application.Services;
using MarketAggregator.Infrastructure;
using MarketAggregator.Worker.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var builder = Host.CreateApplicationBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("MarketAggregator")!;
builder.Services.AddInfrastructure(connectionString);
builder.Services.AddSingleton<AggregationOrchestrator>();
builder.Services.AddHostedService<Worker>();

using var host = builder.Build();
await host.RunAsync();
