namespace MarketAggregator.Core.Options;

public sealed class DeduplicationOptions
{
    public TimeSpan Window { get; set; } = TimeSpan.FromMinutes(2);

    public TimeSpan CleanupInterval { get; set; } = TimeSpan.FromSeconds(15);

    public int MaxEntries { get; set; } = 500_000;

    public IReadOnlyList<string> Validate(string path)
    {
        var errors = new List<string>();

        if (Window <= TimeSpan.Zero)
        {
            errors.Add($"{path}.{nameof(Window)} must be positive.");
        }

        if (CleanupInterval <= TimeSpan.Zero)
        {
            errors.Add($"{path}.{nameof(CleanupInterval)} must be positive.");
        }

        if (CleanupInterval > Window)
        {
            errors.Add($"{path}.{nameof(CleanupInterval)} must not exceed {nameof(Window)}.");
        }

        if (MaxEntries <= 0)
        {
            errors.Add($"{path}.{nameof(MaxEntries)} must be positive.");
        }

        return errors;
    }
}
