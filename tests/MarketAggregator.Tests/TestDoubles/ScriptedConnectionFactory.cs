using System.Collections.Concurrent;
using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Model;

namespace MarketAggregator.Tests.TestDoubles;

public sealed class ScriptedConnectionFactory : IExchangeConnectionFactory
{
    private readonly Dictionary<string, Queue<IExchangeConnection>> _bySource = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, int> _connectCounts = new(StringComparer.Ordinal);

    public ScriptedConnectionFactory Add(string source, params IExchangeConnection[] connections)
    {
        _bySource[source] = new Queue<IExchangeConnection>(connections);
        return this;
    }

    public int ConnectCount(string source)
        => _connectCounts.TryGetValue(source, out var count) ? count : 0;

    public Task<IExchangeConnection> ConnectAsync(SourceDescriptor source, CancellationToken ct)
    {
        _connectCounts.AddOrUpdate(source.Name, 1, static (_, count) => count + 1);

        if (!_bySource.TryGetValue(source.Name, out var queue) || queue.Count == 0)
        {
            return Task.FromException<IExchangeConnection>(
                new InvalidOperationException($"No scripted connection left for '{source.Name}'."));
        }

        return Task.FromResult(queue.Dequeue());
    }
}
