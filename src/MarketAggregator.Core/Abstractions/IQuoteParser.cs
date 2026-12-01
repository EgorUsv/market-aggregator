using MarketAggregator.Core.Model;

namespace MarketAggregator.Core.Abstractions;

public interface IQuoteParser
{
    string Format { get; }

    ParseResult Parse(ReadOnlySpan<byte> utf8Message, string source, DateTimeOffset receivedAt, ParseOutput output);
}
