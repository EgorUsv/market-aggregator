using MarketAggregator.Core.Model;

namespace MarketAggregator.Application.Validators;

public static class TickValidator
{
    public static bool TryValidate(Tick tick, out string? reason)
    {
        if (tick.Timestamp == default) { reason = "invalid_timestamp"; return false; }
        if (tick.Price <= 0) { reason = "non_positive_price"; return false; }
        if (tick.Volume < 0) { reason = "negative_volume"; return false; }
        if (string.IsNullOrWhiteSpace(tick.Ticker)) { reason = "invalid_ticker"; return false; }
        if (string.IsNullOrWhiteSpace(tick.Source)) { reason = "invalid_source"; return false; }
        reason = null;
        return true;
    }
}