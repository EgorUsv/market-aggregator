namespace MarketAggregator.Core.Model;

public enum RejectReason
{
    None = 0,

    MalformedJson,
    MissingField,
    InvalidNumber,
    InvalidTimestamp,
    UnsupportedFormat,

    NonPositivePrice,
    NegativeVolume,
    InvalidTicker,
    TimestampOutOfRange,
    PriceOutOfRange,
    VolumeOutOfRange,

    TooLarge,
    UnexpectedBinary,

    ParserException,

    BufferFull,
    DatabaseRejected,
    Shutdown,
    UnknownSource,
}

public static class RejectReasonExtensions
{
    public static string ToMetricTag(this RejectReason reason) => reason switch
    {
        RejectReason.None => "none",
        RejectReason.MalformedJson => "malformed_json",
        RejectReason.MissingField => "missing_field",
        RejectReason.InvalidNumber => "invalid_number",
        RejectReason.InvalidTimestamp => "invalid_timestamp",
        RejectReason.UnsupportedFormat => "unsupported_format",
        RejectReason.NonPositivePrice => "non_positive_price",
        RejectReason.NegativeVolume => "negative_volume",
        RejectReason.InvalidTicker => "invalid_ticker",
        RejectReason.TimestampOutOfRange => "timestamp_out_of_range",
        RejectReason.PriceOutOfRange => "price_out_of_range",
        RejectReason.VolumeOutOfRange => "volume_out_of_range",
        RejectReason.TooLarge => "too_large",
        RejectReason.UnexpectedBinary => "unexpected_binary",
        RejectReason.ParserException => "parser_exception",
        RejectReason.BufferFull => "buffer_full",
        RejectReason.DatabaseRejected => "db_rejected",
        RejectReason.Shutdown => "shutdown",
        RejectReason.UnknownSource => "unknown_source",
        _ => "other",
    };
}
