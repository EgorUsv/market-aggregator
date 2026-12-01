namespace MarketAggregator.Core.Options;

public sealed class ShutdownOptions
{
    public TimeSpan DrainTimeout { get; set; } = TimeSpan.FromSeconds(25);

    public TimeSpan SourceCloseTimeout { get; set; } = TimeSpan.FromSeconds(2);

    public IReadOnlyList<string> Validate(string path)
    {
        var errors = new List<string>();

        if (DrainTimeout <= TimeSpan.Zero)
        {
            errors.Add($"{path}.{nameof(DrainTimeout)} must be positive.");
        }

        if (SourceCloseTimeout <= TimeSpan.Zero)
        {
            errors.Add($"{path}.{nameof(SourceCloseTimeout)} must be positive.");
        }

        return errors;
    }
}
