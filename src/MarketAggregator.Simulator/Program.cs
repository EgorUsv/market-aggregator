using MarketAggregator.Simulator;
using MarketAggregator.Simulator.Faults;
using MarketAggregator.Simulator.Formats;
using MarketAggregator.Simulator.Generation;
using MarketAggregator.Simulator.Streaming;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

ApplyAddressOverride(builder.Configuration, Environment.GetEnvironmentVariable("ASPNETCORE_URLS"));

var options = new SimulatorOptions();
builder.Configuration.GetSection("Simulator").Bind(options);
if (options.Symbols.Length == 0)
{
    options.Symbols = SimulatorOptions.DefaultSymbols;
}

options.Validate();
builder.Services.AddSingleton(options);

builder.Services.AddSingleton<IQuoteFormatter>(provider => CreateFormatter(provider.GetRequiredService<SimulatorOptions>()));
builder.Services.AddSingleton<MalformedMessageFactory>();
builder.Services.AddSingleton<RecentQuotesRing>();
builder.Services.AddSingleton<FaultStateStore>();
builder.Services.AddSingleton<SubscriberRegistry>();
builder.Services.AddTransient<WebSocketSession>();
builder.Services.AddHostedService<QuoteGenerator>();
builder.Services.AddOpenApi();

var app = builder.Build();

app.UseWebSockets();
app.MapGet("/ws", static async (HttpContext context, WebSocketSession session, CancellationToken ct) => await session.RunAsync(context, ct));
app.MapChaosEndpoints();
app.MapOpenApi();
app.MapScalarApiReference();

await app.RunAsync();

static IQuoteFormatter CreateFormatter(SimulatorOptions options) => options.Format switch
{
    ExchangeFormat.Alpha => new AlphaFormatter(),
    ExchangeFormat.Beta => new BetaFormatter(),
    ExchangeFormat.Gamma => new GammaFormatter(),
    _ => throw new ArgumentOutOfRangeException(nameof(options), options.Format, "Simulator:Format must be alpha, beta or gamma")
};

static void ApplyAddressOverride(ConfigurationManager configuration, string? urls)
{
    if (string.IsNullOrWhiteSpace(urls))
    {
        return;
    }

    var addresses = urls.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    if (addresses.Length == 0)
    {
        return;
    }

    var overrides = new Dictionary<string, string?> { ["Kestrel:Endpoints:Http:Url"] = addresses[0] };
    for (var i = 1; i < addresses.Length; i++)
    {
        overrides[$"Kestrel:Endpoints:Http{i + 1}:Url"] = addresses[i];
    }

    configuration.AddInMemoryCollection(overrides);
}
