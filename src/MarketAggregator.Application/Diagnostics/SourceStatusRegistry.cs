using System.Collections.Concurrent;
using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Model;

namespace MarketAggregator.Application.Diagnostics;

public sealed class SourceStatusRegistry : ISourceStatusRegistry
{
    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly TimeProvider _timeProvider;

    public SourceStatusRegistry(TimeProvider timeProvider) => _timeProvider = timeProvider;

    public void Update(SourceDescriptor source, SourceState state, string? detail = null)
    {
        var entry = _entries.GetOrAdd(source.Name, _ => new Entry(source.Name, source.Format));
        entry.State = state;
        entry.Detail = detail;
        entry.ChangedAt = _timeProvider.GetUtcNow();
    }

    public IReadOnlyList<SourceStatus> Snapshot()
    {
        var result = new List<SourceStatus>(_entries.Count);
        foreach (var entry in _entries.Values)
        {
            result.Add(new SourceStatus(entry.Name, entry.Format, entry.State, entry.ChangedAt, entry.Detail));
        }

        return result;
    }

    private sealed class Entry(string name, string format)
    {
        private const int Uninitialized = -1;
        private int _state = Uninitialized;
        private string? _detail;
        private long _changedAtUtcTicks;

        public string Name { get; } = name;

        public string Format { get; } = format;

        public SourceState State
        {
            get => (SourceState)Volatile.Read(ref _state);
            set => Volatile.Write(ref _state, (int)value);
        }

        public string? Detail
        {
            get => Volatile.Read(ref _detail);
            set => Volatile.Write(ref _detail, value);
        }

        public DateTimeOffset ChangedAt
        {
            get => new(Volatile.Read(ref _changedAtUtcTicks), TimeSpan.Zero);
            set => Volatile.Write(ref _changedAtUtcTicks, value.UtcTicks);
        }
    }
}
