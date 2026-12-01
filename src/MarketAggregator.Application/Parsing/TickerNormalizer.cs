namespace MarketAggregator.Application.Parsing;

public static class TickerNormalizer
{
    private const char CanonicalSeparator = '/';

    public static bool TryNormalize(string raw, out string ticker)
    {
        ticker = string.Empty;

        if (string.IsNullOrEmpty(raw))
        {
            return false;
        }

        var symbol = raw.Trim();
        if (symbol.Length == 0)
        {
            return false;
        }

        var separator = -1;
        for (var i = 0; i < symbol.Length; i++)
        {
            var c = symbol[i];
            if (char.IsControl(c))
            {
                return false;
            }

            if (!IsSeparator(c))
            {
                continue;
            }

            if (separator >= 0)
            {
                return false;
            }

            separator = i;
        }

        if (separator <= 0 || separator == symbol.Length - 1)
        {
            return false;
        }

        var baseAsset = symbol[..separator].ToUpperInvariant();
        var quoteAsset = symbol[(separator + 1)..].ToUpperInvariant();
        ticker = string.Concat(baseAsset, CanonicalSeparator.ToString(), quoteAsset);
        return true;
    }

    private static bool IsSeparator(char c) => c is '-' or '_' or CanonicalSeparator or ' ';
}
