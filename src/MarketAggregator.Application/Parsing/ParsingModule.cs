using MarketAggregator.Application.Parsing.Alpha;
using MarketAggregator.Application.Parsing.Beta;
using MarketAggregator.Application.Parsing.Gamma;
using MarketAggregator.Core.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace MarketAggregator.Application.Parsing;

public static class ParsingModule
{
    public static IServiceCollection AddMarketAggregatorParsing(this IServiceCollection services)
    {
        services.AddSingleton<IQuoteNormalizer<AlphaMessage>, AlphaQuoteNormalizer>();
        services.AddSingleton<IQuoteParser, AlphaQuoteParser>();

        services.AddSingleton<IQuoteNormalizer<BetaMessage>, BetaQuoteNormalizer>();
        services.AddSingleton<IQuoteParser, BetaQuoteParser>();

        services.AddSingleton<IQuoteNormalizer<GammaEnvelope>, GammaQuoteNormalizer>();
        services.AddSingleton<IQuoteParser, GammaQuoteParser>();

        return services;
    }
}
