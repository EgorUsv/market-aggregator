using MarketAggregator.Simulator.Formats;

namespace MarketAggregator.Simulator;

public sealed class SimulatorOptions
{
    public static readonly string[] DefaultSymbols = ["BTC/USD", "ETH/USD", "SOL/USD", "XRP/USD", "LTC/USD"];

    public ExchangeFormat Format { get; set; } = ExchangeFormat.Alpha;

    public string[] Symbols { get; set; } = [];

    public int ReplayBufferSize { get; set; } = 1_000;

    public int PerClientQueueCapacity { get; set; } = 10_000;

    public TimeSpan HeartbeatInterval { get; set; } = TimeSpan.FromSeconds(5);

    public int ReplayOnConnect { get; set; } = 20;

    public TimeSpan PeriodicDuplicateInterval { get; set; } = TimeSpan.Zero;

    public int PeriodicDuplicateCount { get; set; } = 5;

    public void Validate()
    {
        if (ReplayOnConnect < 0 || ReplayOnConnect > ReplayBufferSize)
        {
            throw new ArgumentOutOfRangeException(nameof(ReplayOnConnect), ReplayOnConnect, "Simulator:ReplayOnConnect must be between 0 and ReplayBufferSize");
        }

        if (PeriodicDuplicateInterval < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(PeriodicDuplicateInterval), PeriodicDuplicateInterval, "Simulator:PeriodicDuplicateInterval must not be negative");
        }

        if (PeriodicDuplicateCount <= 0 || PeriodicDuplicateCount > ReplayBufferSize)
        {
            throw new ArgumentOutOfRangeException(nameof(PeriodicDuplicateCount), PeriodicDuplicateCount, "Simulator:PeriodicDuplicateCount must be between 1 and ReplayBufferSize");
        }

        if (ReplayBufferSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(ReplayBufferSize), ReplayBufferSize, "Simulator:ReplayBufferSize must be greater than zero");
        }

        if (PerClientQueueCapacity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(PerClientQueueCapacity), PerClientQueueCapacity, "Simulator:PerClientQueueCapacity must be greater than zero");
        }

        if (HeartbeatInterval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(HeartbeatInterval), HeartbeatInterval, "Simulator:HeartbeatInterval must be greater than zero");
        }

        if (Symbols.Length == 0)
        {
            throw new InvalidOperationException("Simulator:Symbols must contain at least one symbol");
        }
    }
}
