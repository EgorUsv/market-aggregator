using System.Net.WebSockets;
using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Model;
using MarketAggregator.Core.Options;

namespace MarketAggregator.Infrastructure.Transport;

public sealed class WebSocketExchangeConnectionFactory : IExchangeConnectionFactory
{
    private readonly IngestionOptions _ingestion;

    public WebSocketExchangeConnectionFactory(IngestionOptions ingestion)
    {
        ArgumentNullException.ThrowIfNull(ingestion);
        _ingestion = ingestion;
    }

    public async Task<IExchangeConnection> ConnectAsync(SourceDescriptor source, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);

        var socket = new ClientWebSocket();

        try
        {
            ApplyTransportOptions(socket);

            await socket.ConnectAsync(new Uri(source.Url, UriKind.Absolute), ct);
        }
        catch
        {
            socket.Dispose();
            throw;
        }

        return new WebSocketExchangeConnection(socket, _ingestion);
    }

    private void ApplyTransportOptions(ClientWebSocket socket)
    {
        socket.Options.KeepAliveInterval = _ingestion.KeepAliveInterval;
        socket.Options.KeepAliveTimeout = _ingestion.KeepAliveTimeout;

    }
}
