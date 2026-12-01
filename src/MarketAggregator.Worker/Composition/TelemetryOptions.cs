namespace MarketAggregator.Worker.Composition;

public sealed class TelemetryOptions
{
    public const string SectionName = "Telemetry";

    public TimeSpan StatsInterval { get; set; } = TimeSpan.FromSeconds(10);

    public IReadOnlyList<string> Validate(string path)
    {
        var errors = new List<string>();

        if (StatsInterval <= TimeSpan.Zero)
        {
            errors.Add($"{path}.{nameof(StatsInterval)} must be positive.");
        }

        return errors;
    }
}
