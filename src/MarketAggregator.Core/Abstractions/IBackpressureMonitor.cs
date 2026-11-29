using MarketAggregator.Core.Model;

namespace MarketAggregator.Core.Abstractions;

public interface IBackpressureMonitor
{
    void OnPressureDetected(string component, double fillRatio, BackpressureReason? reason = null);
    void OnPressureRelieved(string component);
    void OnItemRejected(string component, BackpressureReason reason, long count = 1);
}