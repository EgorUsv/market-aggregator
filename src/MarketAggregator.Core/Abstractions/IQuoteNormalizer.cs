using MarketAggregator.Core.Model;

namespace MarketAggregator.Core.Abstractions;

public interface IQuoteNormalizer<TRaw>
{
    ParseResult Normalize(TRaw raw, string source, DateTimeOffset receivedAt, ParseOutput output);
}
