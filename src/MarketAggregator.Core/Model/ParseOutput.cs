namespace MarketAggregator.Core.Model;

public sealed class ParseOutput
{
    private readonly List<Tick> _quotes = [];
    private readonly List<RejectReason> _rejections = [];

    public IReadOnlyList<Tick> Quotes => _quotes;

    public IReadOnlyList<RejectReason> Rejections => _rejections;

    public int AcceptedCount => _quotes.Count;

    public ParseOutput() => Reset();

    public void Reset()
    {
        _quotes.Clear();
        _rejections.Clear();
    }

    public void AddQuote(Tick tick) => _quotes.Add(tick);

    public void AddRejection(RejectReason reason) => _rejections.Add(reason);
}
