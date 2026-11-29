using MarketAggregator.Core.Model;

namespace MarketAggregator.Core.Abstractions;

public interface IQuoteNormalizer<TRaw>
{
    Tick Normalize(TRaw raw, string source);
}
