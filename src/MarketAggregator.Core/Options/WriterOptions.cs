namespace MarketAggregator.Core.Options;

public sealed class WriterOptions
{
    public int BatchSize { get; set; } = 1_000;

    public TimeSpan Linger { get; set; } = TimeSpan.FromMilliseconds(200);

    public TimeSpan AttemptTimeout { get; set; } = TimeSpan.FromSeconds(10);

    public TimeSpan StalledAfter { get; set; } = TimeSpan.FromSeconds(3);

    public RetryOptions Retry { get; set; } = new();

    public CircuitBreakerOptions CircuitBreaker { get; set; } = new();

    public IReadOnlyList<string> Validate(string path)
    {
        var errors = new List<string>();

        if (BatchSize <= 0)
        {
            errors.Add($"{path}.{nameof(BatchSize)} must be positive.");
        }

        if (Linger <= TimeSpan.Zero)
        {
            errors.Add($"{path}.{nameof(Linger)} must be positive.");
        }

        if (AttemptTimeout <= TimeSpan.Zero)
        {
            errors.Add($"{path}.{nameof(AttemptTimeout)} must be positive.");
        }

        if (StalledAfter <= TimeSpan.Zero)
        {
            errors.Add($"{path}.{nameof(StalledAfter)} must be positive.");
        }

        errors.AddRange(Retry.Validate($"{path}.{nameof(Retry)}"));
        errors.AddRange(CircuitBreaker.Validate($"{path}.{nameof(CircuitBreaker)}"));
        return errors;
    }
}

public sealed class RetryOptions
{
    public TimeSpan BaseDelay { get; set; } = TimeSpan.FromMilliseconds(200);

    public TimeSpan MaxDelay { get; set; } = TimeSpan.FromSeconds(5);

    public bool UseJitter { get; set; } = true;

    public IReadOnlyList<string> Validate(string path)
    {
        var errors = new List<string>();

        if (BaseDelay <= TimeSpan.Zero)
        {
            errors.Add($"{path}.{nameof(BaseDelay)} must be positive.");
        }

        if (MaxDelay < BaseDelay)
        {
            errors.Add($"{path}.{nameof(MaxDelay)} must not be less than {nameof(BaseDelay)}.");
        }

        return errors;
    }
}

public sealed class CircuitBreakerOptions
{
    private static readonly TimeSpan MinWindow = TimeSpan.FromMilliseconds(500);

    private static readonly TimeSpan MaxWindow = TimeSpan.FromDays(1);

    public double FailureRatio { get; set; } = 0.5;

    public int MinimumThroughput { get; set; } = 3;

    public TimeSpan SamplingDuration { get; set; } = TimeSpan.FromSeconds(10);

    public TimeSpan BreakDuration { get; set; } = TimeSpan.FromSeconds(10);

    public IReadOnlyList<string> Validate(string path)
    {
        var errors = new List<string>();

        if (FailureRatio is <= 0 or > 1)
        {
            errors.Add($"{path}.{nameof(FailureRatio)} must be in the range (0, 1].");
        }

        if (MinimumThroughput < 2)
        {
            errors.Add($"{path}.{nameof(MinimumThroughput)} must be at least 2.");
        }

        if (SamplingDuration < MinWindow || SamplingDuration > MaxWindow)
        {
            errors.Add(
                $"{path}.{nameof(SamplingDuration)} must be in the range [{MinWindow}, {MaxWindow}] - Polly rejects values outside it.");
        }

        if (BreakDuration < MinWindow || BreakDuration > MaxWindow)
        {
            errors.Add(
                $"{path}.{nameof(BreakDuration)} must be in the range [{MinWindow}, {MaxWindow}] - Polly rejects values outside it.");
        }

        return errors;
    }
}
