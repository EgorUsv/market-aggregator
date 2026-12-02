using System.Threading.Channels;
using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Model;

namespace MarketAggregator.Tests.TestDoubles;

public sealed class ScriptedConnection : IExchangeConnection
{
    private readonly Channel<ExchangeMessage> _messages;
    private bool _disposed;

    public ScriptedConnection()
        => _messages = Channel.CreateUnbounded<ExchangeMessage>(
            new UnboundedChannelOptions
            {
                SingleReader = true,
                SingleWriter = false,
                AllowSynchronousContinuations = false,
            });

    public void Enqueue(ExchangeMessage message) => _messages.Writer.TryWrite(message);

    public void EnqueueText(string utf8) => EnqueueText(System.Text.Encoding.UTF8.GetBytes(utf8));

    public void EnqueueText(byte[] utf8) => Enqueue(new ExchangeMessage(utf8, ExchangeMessageKind.Text));

    public void Complete() => _messages.Writer.TryComplete();

    public async ValueTask<ExchangeMessage?> ReceiveAsync(CancellationToken ct)
    {
        if (_disposed)
        {
            return null;
        }

        if (await _messages.Reader.WaitToReadAsync(ct))
        {
            return _messages.Reader.TryRead(out var message) ? message : null;
        }

        return null;
    }

    public Task CloseAsync(CancellationToken ct) => Task.CompletedTask;

    public ValueTask DisposeAsync()
    {
        _disposed = true;
        _messages.Writer.TryComplete();
        return ValueTask.CompletedTask;
    }
}
