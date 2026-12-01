using System.Globalization;

namespace MarketAggregator.Application.Parsing;

public static class ExchangeTimestamps
{
    private const string IsoMicrosecondPattern = "yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'";

    private const long TicksPerMicrosecond = 10L;

    private const long UnixEpochTicks = 621_355_968_000_000_000L;

    private const DateTimeStyles UtcStyles = DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal;

    private static readonly long MinUnixMilliseconds = DateTimeOffset.MinValue.ToUnixTimeMilliseconds();

    private static readonly long MaxUnixMilliseconds = DateTimeOffset.MaxValue.ToUnixTimeMilliseconds();

    private static readonly long MinUnixMicroseconds = (DateTimeOffset.MinValue.UtcTicks - UnixEpochTicks) / TicksPerMicrosecond;

    private static readonly long MaxUnixMicroseconds = (DateTimeOffset.MaxValue.UtcTicks - UnixEpochTicks) / TicksPerMicrosecond;

    private static readonly char[] DateTimeSeparators = ['T', 't', ' '];

    public static bool TryFromIso8601(string? text, out DateTimeOffset timestamp)
    {
        if (string.IsNullOrEmpty(text))
        {
            timestamp = default;
            return false;
        }

        if (DateTimeOffset.TryParseExact(text, IsoMicrosecondPattern, CultureInfo.InvariantCulture, UtcStyles, out timestamp))
        {
            return true;
        }

        if (!HasDateAndTime(text))
        {
            timestamp = default;
            return false;
        }

        return DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, UtcStyles, out timestamp);
    }

    private static bool HasDateAndTime(string text)
    {
        var separator = text.IndexOfAny(DateTimeSeparators);

        return separator > 0 && separator < text.Length - 1 && text.AsSpan(0, separator).Contains('-');
    }

    public static bool TryFromUnixMilliseconds(long milliseconds, out DateTimeOffset timestamp)
    {
        if (milliseconds < MinUnixMilliseconds || milliseconds > MaxUnixMilliseconds)
        {
            timestamp = default;
            return false;
        }

        timestamp = DateTimeOffset.FromUnixTimeMilliseconds(milliseconds);
        return true;
    }

    public static bool TryFromUnixMicroseconds(long microseconds, out DateTimeOffset timestamp)
    {
        if (microseconds < MinUnixMicroseconds || microseconds > MaxUnixMicroseconds)
        {
            timestamp = default;
            return false;
        }

        timestamp = new DateTimeOffset(UnixEpochTicks + microseconds * TicksPerMicrosecond, TimeSpan.Zero);
        return true;
    }
}
