using MarketAggregator.Application.Diagnostics;
using MarketAggregator.Core.Model;

namespace MarketAggregator.Tests.Diagnostics;

public sealed class AccountingMonitorTests
{
    private static PipelineStatsSnapshot Leaking(long buffered = 100, long written = 90)
        => new() { TicksBuffered = buffered, TicksWritten = written, BufferDepth = 7 };

    [Fact]
    public void A_moving_pipeline_never_raises_an_alert()
    {
        var monitor = new AccountingMonitor();

        Assert.Null(monitor.Observe(Leaking(100, 90)));
        Assert.Null(monitor.Observe(Leaking(200, 190)));
        Assert.Null(monitor.Observe(Leaking(300, 290)));
    }

    [Fact]
    public void A_stable_imbalance_on_an_idle_pipeline_is_reported()
    {
        var monitor = new AccountingMonitor();

        Assert.Null(monitor.Observe(Leaking()));
        Assert.Equal(3, monitor.Observe(Leaking()));
    }

    [Fact]
    public void A_balanced_idle_pipeline_is_silent()
    {
        var monitor = new AccountingMonitor();
        var balanced = new PipelineStatsSnapshot { TicksBuffered = 100, TicksWritten = 100 };

        Assert.Null(monitor.Observe(balanced));
        Assert.Null(monitor.Observe(balanced));
    }
}
