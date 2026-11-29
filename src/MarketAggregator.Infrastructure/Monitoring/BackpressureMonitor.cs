using System.Collections.Concurrent;
using System.Threading;
using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Model;

namespace MarketAggregator.Infrastructure.Monitoring;

public sealed class BackpressureMonitor : IBackpressureMonitor
{
    private long _overflowEvents;
    private long _droppedTicks;
    private readonly ConcurrentDictionary<string, double> _componentFillRatios = new();

    public long TotalOverflowEvents => Interlocked.Read(ref _overflowEvents);
    public long TotalDroppedTicks => Interlocked.Read(ref _droppedTicks);

    public void OnPressureDetected(string component, double fillRatio, BackpressureReason? reason = null)
    {
        _componentFillRatios[component] = Math.Clamp(fillRatio, 0.0, 1.0);
        Interlocked.Increment(ref _overflowEvents);
    }

    public void OnPressureRelieved(string component)
    {
        _componentFillRatios.TryRemove(component, out _);
    }

    public void OnItemRejected(string component, BackpressureReason reason, long count = 1)
    {
        if (count <= 0) return;
        Interlocked.Add(ref _droppedTicks, count);
    }

    public double GetFillRatio(string component)
    {
        return _componentFillRatios.TryGetValue(component, out var ratio) ? ratio : 0.0;
    }

    public double MaxFillRatio
    {
        get
        {
            double max = 0.0;
            foreach (var ratio in _componentFillRatios.Values)
            {
                if (ratio > max) max = ratio;
            }
            return max;
        }
    }
}