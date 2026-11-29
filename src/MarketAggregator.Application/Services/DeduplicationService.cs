using System.Collections.Concurrent;
using System.Threading;

namespace MarketAggregator.Application.Services;

public sealed class DeduplicationService<TKey> : IDisposable where TKey : notnull
{
    private readonly ConcurrentDictionary<TKey, long> _seen = new();
    private readonly Timer _janitor;
    private readonly long _windowMs;
    private long _count;
    private int _disposed;

    public DeduplicationService(TimeSpan window, TimeSpan cleanupInterval)
    {
        _windowMs = (long)window.TotalMilliseconds;
        _janitor = new Timer(Cleanup, null, cleanupInterval, cleanupInterval);
    }

    public long Count => Interlocked.Read(ref _count);

    public bool TryAdd(TKey key)
    {
        if (_disposed == 1)
            return false;

        var now = Environment.TickCount64;
        var expiry = now + _windowMs;

        while (true)
        {
            if (!_seen.TryGetValue(key, out var currentExpiry))
            {
                if (_seen.TryAdd(key, expiry))
                {
                    Interlocked.Increment(ref _count);
                    return true;
                }
                continue;
            }

            if (currentExpiry <= now)
            {
                if (_seen.TryUpdate(key, expiry, currentExpiry))
                    return true;
                continue;
            }

            return false;
        }
    }

    private void Cleanup(object? state)
    {
        if (_disposed == 1)
            return;

        var now = Environment.TickCount64;

        foreach (var kvp in _seen)
        {
            if (kvp.Value > now)
                continue;

            if (_seen.TryRemove(kvp))
                Interlocked.Decrement(ref _count);
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
            return;

        _janitor.Dispose();
        _seen.Clear();
        Interlocked.Exchange(ref _count, 0);
    }
}
