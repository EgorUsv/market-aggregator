using MarketAggregator.Application.Parsing.Json;
using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Model;

namespace MarketAggregator.Application.Parsing.Gamma;

public sealed class GammaQuoteParser : IQuoteParser
{
    private readonly IQuoteNormalizer<GammaEnvelope> _normalizer;

    public GammaQuoteParser(IQuoteNormalizer<GammaEnvelope> normalizer) => _normalizer = normalizer;

    public string Format => "gamma";

    public ParseResult Parse(ReadOnlySpan<byte> utf8Message, string source, DateTimeOffset receivedAt, ParseOutput output)
        => JsonFrameParser.Parse(utf8Message, GammaJsonContext.Default.GammaEnvelope, source, receivedAt, output, _normalizer);
}
