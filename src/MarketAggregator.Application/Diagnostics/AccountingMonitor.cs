using MarketAggregator.Core.Model;

namespace MarketAggregator.Application.Diagnostics;

public sealed class AccountingMonitor
{
    private readonly Lock _gate = new();
    private PipelineStatsSnapshot? _previous;

    public long? Observe(PipelineStatsSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        lock (_gate)
        {
            var previous = _previous;
            _previous = snapshot;

            if (previous is null || snapshot.Unaccounted == 0)
            {
                return null;
            }

            var quiet = Movement(previous) == Movement(snapshot);
            var stable = previous.Unaccounted == snapshot.Unaccounted;

            return quiet && stable ? snapshot.Unaccounted : null;
        }
    }

    private static (long, long, long, long, long, long, int, int) Movement(PipelineStatsSnapshot s)
        => (s.TicksBuffered, s.TicksWritten, s.DuplicatesInDatabase, s.TicksPoisoned, s.TicksDropped,
            s.TicksDroppedBeforeBuffer, s.BufferDepth, s.UpcomingInFlight);
}
