using MarketAggregator.Application.Parsing.Json;
using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Model;

namespace MarketAggregator.Application.Parsing.Beta;

public sealed class BetaQuoteParser : IQuoteParser
{
    private readonly IQuoteNormalizer<BetaMessage> _normalizer;

    public BetaQuoteParser(IQuoteNormalizer<BetaMessage> normalizer) => _normalizer = normalizer;

    public string Format => "beta";

    public ParseResult Parse(ReadOnlySpan<byte> utf8Message, string source, DateTimeOffset receivedAt, ParseOutput output)
        => JsonFrameParser.Parse(utf8Message, BetaJsonContext.Default.BetaMessage, source, receivedAt, output, _normalizer);
}
