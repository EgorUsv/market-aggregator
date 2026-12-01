using MarketAggregator.Core.Model;

namespace MarketAggregator.Core.Abstractions;

public interface IExchangeConnection : IAsyncDisposable
{
    ValueTask<ExchangeMessage?> ReceiveAsync(CancellationToken ct);

    Task CloseAsync(CancellationToken ct);
}

public interface IExchangeConnectionFactory
{
    Task<IExchangeConnection> ConnectAsync(SourceDescriptor source, CancellationToken ct);
}
