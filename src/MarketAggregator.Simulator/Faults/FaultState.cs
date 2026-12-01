namespace MarketAggregator.Simulator.Faults;

public sealed record FaultState
{
    public static FaultState Clear { get; } = new();

    public int TicksPerSecond { get; init; }

    public DateTimeOffset? FrozenUntil { get; init; }

    public bool Frozen => FrozenUntil is { } until && until > DateTimeOffset.UtcNow;
}

public sealed class FaultStateStore
{
    private FaultState _current = FaultState.Clear;

    public FaultState Current => Volatile.Read(ref _current);

    public FaultState Apply(Func<FaultState, FaultState> update)
    {
        while (true)
        {
            var before = Volatile.Read(ref _current);
            var after = update(before);
            if (ReferenceEquals(Interlocked.CompareExchange(ref _current, after, before), before))
            {
                return after;
            }
        }
    }
}
