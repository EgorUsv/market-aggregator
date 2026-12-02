using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Model;

namespace MarketAggregator.Tests.TestDoubles;

public sealed class FakeConnectionFactory : IExchangeConnectionFactory
{
    private readonly Queue<IExchangeConnection> _connections;

    public FakeConnectionFactory(params IExchangeConnection[] connections)
        => _connections = new Queue<IExchangeConnection>(connections);

    public int ConnectCount { get; private set; }

    public List<SourceDescriptor> ConnectedSources { get; } = [];

    public Task<IExchangeConnection> ConnectAsync(SourceDescriptor source, CancellationToken ct)
    {
        ConnectCount++;
        ConnectedSources.Add(source);

        if (_connections.Count == 0)
        {
            return Task.FromException<IExchangeConnection>(
                new InvalidOperationException("No scripted connections left."));
        }

        return Task.FromResult(_connections.Dequeue());
    }
}
