using System.Buffers;
using System.Net.WebSockets;
using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Model;
using MarketAggregator.Core.Options;

namespace MarketAggregator.Infrastructure.Transport;

public sealed class WebSocketExchangeConnection : IExchangeConnection
{
    private const int InitialBufferBytes = 16 * 1024;

    private readonly ClientWebSocket _socket;
    private readonly ArrayPool<byte> _pool;
    private readonly int _maxMessageBytes;
    private readonly int _hardMaxMessageBytes;

    private byte[] _buffer;
    private int _capacity;
    private int _length;
    private bool _remoteClosed;
    private bool _faulted;
    private bool _disposed;

    public WebSocketExchangeConnection(ClientWebSocket socket, IngestionOptions ingestion, ArrayPool<byte>? pool = null)
    {
        ArgumentNullException.ThrowIfNull(socket);
        ArgumentNullException.ThrowIfNull(ingestion);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ingestion.MaxMessageBytes);

        _socket = socket;
        _pool = pool ?? ArrayPool<byte>.Shared;
        _maxMessageBytes = ingestion.MaxMessageBytes;
        _hardMaxMessageBytes = Math.Max(ingestion.HardMaxMessageBytes, ingestion.MaxMessageBytes);

        _capacity = Math.Min(_maxMessageBytes, InitialBufferBytes);
        _buffer = _pool.Rent(_capacity);
    }

    public async ValueTask<ExchangeMessage?> ReceiveAsync(CancellationToken ct)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_remoteClosed)
        {
            return null;
        }

        if (_faulted)
        {
            throw new WebSocketException("The connection was closed after exceeding the hard message size limit.");
        }

        _length = 0;
        var oversize = false;
        var total = 0L;

        while (true)
        {
            var slot = NextSlot(ref oversize);
            ValueWebSocketReceiveResult result;

            try
            {
                result = await _socket.ReceiveAsync(slot, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                _socket.Abort();
                throw;
            }

            if (result.MessageType == WebSocketMessageType.Close)
            {
                _remoteClosed = true;
                _length = 0;
                return null;
            }

            total += result.Count;

            if (total > _hardMaxMessageBytes)
            {
                await FaultOnTooBigAsync(ct);
                throw new WebSocketException(
                    $"A source message exceeded the hard limit of {_hardMaxMessageBytes} bytes: closed with code 1009.");
            }

            if (!oversize)
            {
                _length += result.Count;
            }

            if (result.EndOfMessage)
            {
                return oversize
                    ? new ExchangeMessage(ReadOnlyMemory<byte>.Empty, ExchangeMessageKind.Oversize)
                    : new ExchangeMessage(_buffer.AsMemory(0, _length), ToKind(result.MessageType));
            }
        }
    }

    public async Task CloseAsync(CancellationToken ct)
    {
        if (_disposed || _faulted)
        {
            return;
        }

        if (_socket.State is not (WebSocketState.Open or WebSocketState.CloseSent))
        {
            return;
        }

        try
        {
            await _socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "The aggregator is closing the connection.", ct);
        }
        catch (WebSocketException)
        {
        }
        catch (InvalidOperationException)
        {
        }
    }

    public ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return default;
        }

        _disposed = true;

        var buffer = _buffer;
        _buffer = [];
        _length = 0;
        _capacity = 0;

        if (buffer.Length > 0)
        {
            _pool.Return(buffer);
        }

        _socket.Dispose();

        return default;
    }

    private Memory<byte> NextSlot(ref bool oversize)
    {
        if (oversize)
        {
            return _buffer.AsMemory(0, _capacity);
        }

        if (_length < _capacity)
        {
            return _buffer.AsMemory(_length, _capacity - _length);
        }

        if (_capacity >= _maxMessageBytes)
        {
            oversize = true;
            return _buffer.AsMemory(0, _capacity);
        }

        Grow();

        return _buffer.AsMemory(_length, _capacity - _length);
    }

    private void Grow()
    {
        var doubled = (long)_capacity * 2;
        var target = (int)Math.Min(_maxMessageBytes, doubled);

        if (target <= _capacity)
        {
            target = _maxMessageBytes;
        }

        var next = _pool.Rent(target);
        Array.Copy(_buffer, 0, next, 0, _length);
        _pool.Return(_buffer);

        _buffer = next;
        _capacity = target;
    }

    private async Task FaultOnTooBigAsync(CancellationToken ct)
    {
        _faulted = true;

        try
        {
            if (_socket.State is WebSocketState.Open or WebSocketState.CloseSent)
            {
                await _socket.CloseOutputAsync(WebSocketCloseStatus.MessageTooBig, "Message exceeds hard size limit.", ct);
            }
        }
        catch (WebSocketException)
        {
        }
        catch (InvalidOperationException)
        {
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static ExchangeMessageKind ToKind(WebSocketMessageType type)
        => type == WebSocketMessageType.Text ? ExchangeMessageKind.Text : ExchangeMessageKind.Binary;
}
