using System.Collections.Concurrent;
using MarketAggregator.Core.Model;

namespace MarketAggregator.Application.Services;

public sealed class DeduplicationService
{
    private readonly ConcurrentDictionary<TickDeduplicationKey, long> _seen = new();
    private readonly TimeProvider _timeProvider;
    private readonly TimeSpan _cleanupInterval;
    private readonly long _windowTicks;
    private readonly int _maxEntries;
    private long _entries;
    private long _overflow;

    public DeduplicationService(Core.Options.DeduplicationOptions options, TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
        _cleanupInterval = options.CleanupInterval;
        _maxEntries = options.MaxEntries;
        _windowTicks = (long)(options.Window.TotalSeconds * timeProvider.TimestampFrequency);
    }

    public enum Outcome
    {
        Accepted,

        Duplicate,

        Overflow,
    }

    public long Entries => Interlocked.Read(ref _entries);

    public long OverflowCount => Interlocked.Read(ref _overflow);

    public int MaxEntries => _maxEntries;

    public Outcome TryAdd(in TickDeduplicationKey key)
    {
        var now = _timeProvider.GetTimestamp();
        var expiry = now + _windowTicks;

        while (true)
        {
            if (_seen.TryGetValue(key, out var currentExpiry))
            {
                if (currentExpiry > now)
                {
                    return Outcome.Duplicate;
                }

                if (_seen.TryUpdate(key, expiry, currentExpiry))
                {
                    return Outcome.Accepted;
                }

                continue;
            }

            if (Interlocked.Increment(ref _entries) > _maxEntries)
            {
                Interlocked.Decrement(ref _entries);

                if (_seen.ContainsKey(key))
                {
                    continue;
                }

                Interlocked.Increment(ref _overflow);
                return Outcome.Overflow;
            }

            if (_seen.TryAdd(key, expiry))
            {
                return Outcome.Accepted;
            }

            Interlocked.Decrement(ref _entries);
        }
    }

    public async Task RunCleanupAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(_cleanupInterval, _timeProvider);
        while (await timer.WaitForNextTickAsync(ct))
        {
            RemoveExpired();
        }
    }

    public long RemoveExpired()
    {
        var now = _timeProvider.GetTimestamp();
        var removed = 0L;

        foreach (var entry in _seen)
        {
            if (entry.Value > now)
            {
                continue;
            }

            if (_seen.TryRemove(entry))
            {
                Interlocked.Decrement(ref _entries);
                removed++;
            }
        }

        return removed;
    }

    public void Clear()
    {
        _seen.Clear();
        Interlocked.Exchange(ref _entries, 0);
    }
}
