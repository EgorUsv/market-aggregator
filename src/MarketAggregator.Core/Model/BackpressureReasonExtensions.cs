namespace MarketAggregator.Core.Model;

public static class BackpressureReasonExtensions
{
    public static string ToMetricTag(this BackpressureReason reason) => reason switch
    {
        BackpressureReason.ChannelFull => "channel_full",
        BackpressureReason.OverflowFull => "overflow_full",
        BackpressureReason.DbWriteSlow => "db_write_slow",
        BackpressureReason.DiskQuota => "disk_quota",
        BackpressureReason.ValidationFailed => "validation_failed",
        BackpressureReason.Duplicate => "duplicate",
        _ => "other"
    };
}