namespace MarketAggregator.Core.Options;

public sealed class IngestionOptions
{
    public TimeSpan ConnectTimeout { get; set; } = TimeSpan.FromSeconds(10);

    public TimeSpan IdleTimeout { get; set; } = TimeSpan.FromSeconds(15);

    public TimeSpan KeepAliveInterval { get; set; } = TimeSpan.FromSeconds(5);

    public TimeSpan KeepAliveTimeout { get; set; } = TimeSpan.FromSeconds(10);

    public int MaxMessageBytes { get; set; } = 1_048_576;

    public int HardMaxMessageBytes { get; set; } = 16_777_216;

    public TimeSpan StableSessionAfter { get; set; } = TimeSpan.FromSeconds(10);

    public ReconnectOptions Reconnect { get; set; } = new();

    public IReadOnlyList<string> Validate(string path)
    {
        var errors = new List<string>();

        if (ConnectTimeout <= TimeSpan.Zero)
        {
            errors.Add($"{path}.{nameof(ConnectTimeout)} must be positive.");
        }

        if (IdleTimeout <= TimeSpan.Zero)
        {
            errors.Add($"{path}.{nameof(IdleTimeout)} must be positive.");
        }

        if (KeepAliveInterval <= TimeSpan.Zero)
        {
            errors.Add($"{path}.{nameof(KeepAliveInterval)} must be positive.");
        }

        if (KeepAliveTimeout < KeepAliveInterval)
        {
            errors.Add($"{path}.{nameof(KeepAliveTimeout)} must not be less than {nameof(KeepAliveInterval)}.");
        }

        if (MaxMessageBytes <= 0)
        {
            errors.Add($"{path}.{nameof(MaxMessageBytes)} must be positive.");
        }

        if (HardMaxMessageBytes < MaxMessageBytes)
        {
            errors.Add($"{path}.{nameof(HardMaxMessageBytes)} must not be less than {nameof(MaxMessageBytes)}.");
        }

        if (StableSessionAfter <= TimeSpan.Zero)
        {
            errors.Add($"{path}.{nameof(StableSessionAfter)} must be positive.");
        }

        errors.AddRange(Reconnect.Validate($"{path}.{nameof(Reconnect)}"));
        return errors;
    }
}

public sealed class ReconnectOptions
{
    public TimeSpan InitialDelay { get; set; } = TimeSpan.FromMilliseconds(500);

    public TimeSpan MaxDelay { get; set; } = TimeSpan.FromSeconds(30);

    public bool UseJitter { get; set; } = true;

    public IReadOnlyList<string> Validate(string path)
    {
        var errors = new List<string>();

        if (InitialDelay <= TimeSpan.Zero)
        {
            errors.Add($"{path}.{nameof(InitialDelay)} must be positive.");
        }

        if (MaxDelay < InitialDelay)
        {
            errors.Add($"{path}.{nameof(MaxDelay)} must not be less than {nameof(InitialDelay)}.");
        }

        return errors;
    }
}
