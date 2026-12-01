namespace MarketAggregator.Core.Model;

public enum ParseStatus
{
    Accepted,

    Ignored,

    Rejected,
}

public readonly struct ParseResult
{
    private ParseResult(ParseStatus status, RejectReason reason, string? messageType)
    {
        Status = status;
        Reason = reason;
        MessageType = messageType;
    }

    public ParseStatus Status { get; }

    public RejectReason Reason { get; }

    public string? MessageType { get; }

    public static ParseResult Accepted() => new(ParseStatus.Accepted, RejectReason.None, null);

    public static ParseResult Ignored(string? messageType) => new(ParseStatus.Ignored, RejectReason.None, messageType);

    public static ParseResult Rejected(RejectReason reason) => new(ParseStatus.Rejected, reason, null);
}
