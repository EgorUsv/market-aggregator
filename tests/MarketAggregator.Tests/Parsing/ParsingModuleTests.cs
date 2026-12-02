using MarketAggregator.Application.Parsing;
using MarketAggregator.Core.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace MarketAggregator.Tests.Parsing;

public sealed class ParsingModuleTests
{
    [Fact]
    public void Every_parser_in_the_assembly_is_registered_without_listing_it()
    {
        using var provider = new ServiceCollection()
            .AddMarketAggregatorParsing()
            .AddSingleton<IQuoteParserRegistry, QuoteParserRegistry>()
            .BuildServiceProvider();

        var registry = provider.GetRequiredService<IQuoteParserRegistry>();

        Assert.Equal(["alpha", "beta", "gamma"], registry.Formats.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Registering_the_same_assembly_twice_does_not_duplicate_formats()
    {
        using var provider = new ServiceCollection()
            .AddMarketAggregatorParsing()
            .AddMarketAggregatorParsing()
            .AddSingleton<IQuoteParserRegistry, QuoteParserRegistry>()
            .BuildServiceProvider();

        Assert.Equal(3, provider.GetRequiredService<IQuoteParserRegistry>().Formats.Count);
    }
}
