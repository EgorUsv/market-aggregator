namespace MarketAggregator.Core.Options;

public sealed class BufferOptions
{
    public int Capacity { get; set; } = 10_000;

    public double DegradedAtFill { get; set; } = 0.8;

    public IReadOnlyList<string> Validate(string path)
    {
        var errors = new List<string>();

        if (Capacity <= 0)
        {
            errors.Add($"{path}.{nameof(Capacity)} must be positive.");
        }

        if (DegradedAtFill is <= 0 or > 1)
        {
            errors.Add($"{path}.{nameof(DegradedAtFill)} must be in the range (0, 1].");
        }

        return errors;
    }
}
