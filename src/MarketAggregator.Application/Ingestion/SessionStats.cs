namespace MarketAggregator.Application.Ingestion;

public sealed class SessionStats
{
    private readonly TimeProvider _timeProvider;
    private readonly long _startedAt;

    public SessionStats(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
        _startedAt = timeProvider.GetTimestamp();
    }

    public int Messages { get; private set; }

    public TimeSpan Duration => _timeProvider.GetElapsedTime(_startedAt, _timeProvider.GetTimestamp());

    public void MarkActivity()
    {
        Messages++;
    }

    public bool IsStable(TimeSpan stableSessionAfter)
        => Messages > 0 && Duration >= stableSessionAfter;
}
