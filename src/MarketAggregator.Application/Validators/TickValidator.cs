using System.Text.RegularExpressions;
using MarketAggregator.Core.Model;
using MarketAggregator.Core.Options;

namespace MarketAggregator.Application.Validators;

public sealed class TickValidator
{
    private readonly ValidationOptions _options;
    private readonly Regex _tickerPattern;
    private readonly TimeProvider _timeProvider;

    public TickValidator(ValidationOptions options, TimeProvider timeProvider)
    {
        _options = options;
        _timeProvider = timeProvider;
        _tickerPattern = new Regex(options.TickerPattern, RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    }

    public bool TryValidate(Tick tick, out RejectReason reason)
    {
        if (tick.Price <= 0m)
        {
            reason = RejectReason.NonPositivePrice;
            return false;
        }

        if (tick.Price > _options.MaxPrice)
        {
            reason = RejectReason.PriceOutOfRange;
            return false;
        }

        if (tick.Volume < 0m)
        {
            reason = RejectReason.NegativeVolume;
            return false;
        }

        if (tick.Volume > _options.MaxVolume)
        {
            reason = RejectReason.VolumeOutOfRange;
            return false;
        }

        if (string.IsNullOrEmpty(tick.Ticker) || !_tickerPattern.IsMatch(tick.Ticker))
        {
            reason = RejectReason.InvalidTicker;
            return false;
        }

        if (tick.Timestamp == default)
        {
            reason = RejectReason.InvalidTimestamp;
            return false;
        }

        var now = _timeProvider.GetUtcNow();
        if (tick.Timestamp > now + _options.MaxClockSkew || tick.Timestamp < now - _options.MaxTickAge)
        {
            reason = RejectReason.TimestampOutOfRange;
            return false;
        }

        reason = RejectReason.None;
        return true;
    }
}
