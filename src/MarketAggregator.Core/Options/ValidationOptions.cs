using System.Text.RegularExpressions;

namespace MarketAggregator.Core.Options;

public sealed class ValidationOptions
{
    public TimeSpan MaxClockSkew { get; set; } = TimeSpan.FromSeconds(5);

    public TimeSpan MaxTickAge { get; set; } = TimeSpan.FromHours(24);

    public string TickerPattern { get; set; } = "^[A-Z0-9]{1,15}/[A-Z0-9]{1,15}$";

    public IReadOnlyList<string> Validate(string path)
    {
        var errors = new List<string>();

        if (MaxClockSkew <= TimeSpan.Zero)
        {
            errors.Add($"{path}.{nameof(MaxClockSkew)} must be positive.");
        }

        if (MaxTickAge <= TimeSpan.Zero)
        {
            errors.Add($"{path}.{nameof(MaxTickAge)} must be positive.");
        }

        try
        {
            _ = Regex.Match(string.Empty, TickerPattern, RegexOptions.NonBacktracking);
        }
        catch (ArgumentException)
        {
            errors.Add($"{path}.{nameof(TickerPattern)} is not a valid regular expression.");
        }

        return errors;
    }
}
