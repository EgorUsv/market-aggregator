using MarketAggregator.Core.Abstractions;

namespace MarketAggregator.Application.Parsing;

public interface IQuoteParserRegistry
{
    IReadOnlyCollection<string> Formats { get; }

    bool TryGet(string format, out IQuoteParser parser);

    IQuoteParser Resolve(string format);
}
