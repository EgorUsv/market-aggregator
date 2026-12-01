namespace MarketAggregator.Core.Model;

public sealed record SourceDescriptor(string Name, string Format, string Url);

public enum SourceState
{
    Connecting,
    Connected,
    BackingOff,
    FormatDrift,
    Stopped,
}

public sealed record SourceStatus(
    string Name,
    string Format,
    SourceState State,
    DateTimeOffset ChangedAt,
    string? Detail);
