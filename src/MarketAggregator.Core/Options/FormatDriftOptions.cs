namespace MarketAggregator.Core.Options;

public sealed class FormatDriftOptions
{
    public TimeSpan Window { get; set; } = TimeSpan.FromSeconds(30);

    public int MinMessages { get; set; } = 50;

    public double RejectRatioThreshold { get; set; } = 0.5;

    public IReadOnlyList<string> Validate(string path)
    {
        var errors = new List<string>();

        if (Window <= TimeSpan.Zero)
        {
            errors.Add($"{path}.{nameof(Window)} must be positive.");
        }

        if (MinMessages <= 0)
        {
            errors.Add($"{path}.{nameof(MinMessages)} must be positive.");
        }

        if (RejectRatioThreshold is <= 0 or > 1)
        {
            errors.Add($"{path}.{nameof(RejectRatioThreshold)} must be in the range (0, 1].");
        }

        return errors;
    }
}
