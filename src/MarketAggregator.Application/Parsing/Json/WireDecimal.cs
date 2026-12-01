using System.Globalization;

namespace MarketAggregator.Application.Parsing.Json;

public static class WireDecimal
{
    private const NumberStyles AllowedStyles = NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign;

    public static bool TryParse(string? text, out decimal value)
        => decimal.TryParse(text, AllowedStyles, CultureInfo.InvariantCulture, out value);
}
