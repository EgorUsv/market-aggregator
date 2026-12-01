using MarketAggregator.Core.Options;

namespace MarketAggregator.Application.Ingestion;

public sealed class FormatDriftDetector
{
    private readonly FormatDriftOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly long _windowTicks;
    private readonly Queue<Sample> _samples = new();
    private readonly Lock _gate = new();
    private int _inWindow;
    private int _rejectedInWindow;

    public FormatDriftDetector(FormatDriftOptions options, TimeProvider timeProvider)
    {
        _options = options;
        _timeProvider = timeProvider;
        _windowTicks = (long)(options.Window.TotalSeconds * timeProvider.TimestampFrequency);
    }

    public bool IsDrifting { get; private set; }

    public bool Record(bool rejected)
    {
        var now = _timeProvider.GetTimestamp();

        lock (_gate)
        {
            _samples.Enqueue(new Sample(now, rejected));
            _inWindow++;
            if (rejected)
            {
                _rejectedInWindow++;
            }

            PruneExpired(now);
            Evaluate();
        }

        return IsDrifting;
    }

    public double RejectRatio
    {
        get
        {
            lock (_gate)
            {
                return _inWindow == 0 ? 0 : (double)_rejectedInWindow / _inWindow;
            }
        }
    }

    private void PruneExpired(long now)
    {
        while (_samples.Count > 0 && now - _samples.Peek().Timestamp > _windowTicks)
        {
            var oldest = _samples.Dequeue();
            _inWindow--;
            if (oldest.Rejected)
            {
                _rejectedInWindow--;
            }
        }
    }

    private void Evaluate()
    {
        if (_inWindow < _options.MinMessages)
        {
            IsDrifting = false;
            return;
        }

        var ratio = (double)_rejectedInWindow / _inWindow;

        IsDrifting = IsDrifting
            ? ratio >= _options.RejectRatioThreshold / 2
            : ratio > _options.RejectRatioThreshold;
    }

    private readonly record struct Sample(long Timestamp, bool Rejected);
}
