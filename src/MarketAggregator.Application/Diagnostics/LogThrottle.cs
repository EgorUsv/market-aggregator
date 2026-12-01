using System.Collections.Concurrent;

namespace MarketAggregator.Application.Diagnostics;

public sealed class LogThrottle
{
    private readonly ConcurrentDictionary<string, Slot> _slots = new();
    private readonly TimeProvider _timeProvider;
    private readonly TimeSpan _minInterval;

    public LogThrottle(TimeProvider timeProvider, TimeSpan? minInterval = null)
    {
        _timeProvider = timeProvider;
        _minInterval = minInterval ?? TimeSpan.FromSeconds(10);
    }

    public readonly record struct Decision(bool ShouldLog, long SuppressedSinceLast);

    public Decision Decide(string key)
    {
        var now = _timeProvider.GetTimestamp();
        var slot = _slots.GetOrAdd(key, static _ => new Slot());

        lock (slot)
        {
            if (slot.LastLoggedTicks == 0 || Elapsed(slot.LastLoggedTicks, now) >= _minInterval)
            {
                var suppressed = slot.Suppressed;
                slot.Suppressed = 0;
                slot.LastLoggedTicks = now;
                return new Decision(true, suppressed);
            }

            slot.Suppressed++;
            return new Decision(false, slot.Suppressed);
        }
    }

    private TimeSpan Elapsed(long from, long to)
        => _timeProvider.GetElapsedTime(from, to);

    private sealed class Slot
    {
        public long LastLoggedTicks;
        public long Suppressed;
    }
}
