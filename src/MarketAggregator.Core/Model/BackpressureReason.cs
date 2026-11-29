namespace MarketAggregator.Core.Model;

public enum BackpressureReason
{
    ChannelFull,
    OverflowFull,
    DbWriteSlow,
    DiskQuota,
    ValidationFailed,
    Duplicate,
    Other
}