namespace MarketAggregator.Simulator.Generation;

public sealed class RecentQuotesRing
{
    private readonly PublishedMessage?[] _slots;
    private readonly Lock _gate = new();
    private int _cursor;
    private int _count;

    public RecentQuotesRing(SimulatorOptions options)
    {
        _slots = new PublishedMessage?[options.ReplayBufferSize];
    }

    public int Capacity => _slots.Length;

    public void Add(PublishedMessage message)
    {
        lock (_gate)
        {
            _slots[_cursor] = message;
            _cursor = (_cursor + 1) % _slots.Length;
            if (_count < _slots.Length)
            {
                _count++;
            }
        }
    }

    public void CopyLatest(List<PublishedMessage> destination, int maxCount)
    {
        ArgumentNullException.ThrowIfNull(destination);

        lock (_gate)
        {
            var take = Math.Min(maxCount, _count);
            destination.EnsureCapacity(destination.Count + take);

            var start = (_cursor - take + _slots.Length) % _slots.Length;
            for (var i = 0; i < take; i++)
            {
                destination.Add(_slots[(start + i) % _slots.Length]!);
            }
        }
    }
}
