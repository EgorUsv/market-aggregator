using MarketAggregator.Application.Parsing.Json;
using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Model;

namespace MarketAggregator.Application.Parsing.Alpha;

public sealed class AlphaQuoteParser : IQuoteParser
{
    private readonly IQuoteNormalizer<AlphaMessage> _normalizer;

    public AlphaQuoteParser(IQuoteNormalizer<AlphaMessage> normalizer) => _normalizer = normalizer;

    public string Format => "alpha";

    public ParseResult Parse(ReadOnlySpan<byte> utf8Message, string source, DateTimeOffset receivedAt, ParseOutput output)
        => JsonFrameParser.Parse(utf8Message, AlphaJsonContext.Default.AlphaMessage, source, receivedAt, output, _normalizer);
}
