using System.Net.WebSockets;
using MarketAggregator.Simulator.Faults;
using MarketAggregator.Simulator.Generation;

namespace MarketAggregator.Simulator.Streaming;

public sealed partial class WebSocketSession
{
    [LoggerMessage(EventId = 30, Level = LogLevel.Warning, Message = "Rejected a non-WebSocket request from {RemoteIp} on /ws")]
    private static partial void LogNonWebSocketRequest(ILogger logger, string? remoteIp);

    [LoggerMessage(EventId = 32, Level = LogLevel.Warning, Message = "{Tag}: disconnect fault applied to the connection")]
    private static partial void LogFaultDisconnect(ILogger logger, string tag);

    [LoggerMessage(EventId = 33, Level = LogLevel.Warning, Message = "{Tag}: stopped reading for {Timeout}s, aborting")]
    private static partial void LogSendTimedOut(ILogger logger, string tag, double timeout);

    [LoggerMessage(EventId = 34, Level = LogLevel.Warning, Message = "{Tag}: socket error: {Error}")]
    private static partial void LogSocketError(ILogger logger, string tag, string error);

    [LoggerMessage(EventId = 35, Level = LogLevel.Information, Message = "{Tag}: evicted as a slow consumer")]
    private static partial void LogEvicted(ILogger logger, string tag);

    private const int ReceiveBufferSize = 8_192;
    private static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(5);

    private readonly SubscriberRegistry _registry;
    private readonly FaultStateStore _faults;
    private readonly RecentQuotesRing _ring;
    private readonly SimulatorOptions _options;
    private readonly ILogger<WebSocketSession> _logger;

    public WebSocketSession(
        SubscriberRegistry registry,
        FaultStateStore faults,
        RecentQuotesRing ring,
        SimulatorOptions options,
        ILogger<WebSocketSession> logger)
    {
        _registry = registry;
        _faults = faults;
        _ring = ring;
        _options = options;
        _logger = logger;
    }

    public async Task RunAsync(HttpContext context, CancellationToken ct)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            LogNonWebSocketRequest(_logger, context.Connection.RemoteIpAddress?.ToString());
            return;
        }

        using var socket = await context.WebSockets.AcceptWebSocketAsync();

        var replay = new List<PublishedMessage>(_options.ReplayOnConnect);
        if (_options.ReplayOnConnect > 0)
        {
            _ring.CopyLatest(replay, _options.ReplayOnConnect);
        }

        var subscriber = _registry.Connect(context.Connection.RemoteIpAddress?.ToString(), replay);

        try
        {
            using var gate = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var receive = ReceiveLoopAsync(socket, subscriber.Tag, gate.Token);
            var send = SendLoopAsync(subscriber, socket, subscriber.Tag, gate.Token);

            try
            {
                await Task.WhenAny(receive, send);
            }
            finally
            {
                gate.Cancel();
                await Task.WhenAll(receive, send);
            }
        }
        finally
        {
            _registry.Disconnect(subscriber.Id);
        }
    }

    private async Task ReceiveLoopAsync(WebSocket socket, string tag, CancellationToken ct)
    {
        var buffer = new byte[ReceiveBufferSize];

        try
        {
            while (socket.State == WebSocketState.Open)
            {
                var result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), ct);
                if (result.MessageType != WebSocketMessageType.Close)
                {
                    continue;
                }

                await CloseAsync(
                    socket,
                    result.CloseStatus ?? WebSocketCloseStatus.NormalClosure,
                    result.CloseStatusDescription ?? "client closed",
                    CancellationToken.None);
                return;
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (WebSocketException ex)
        {
            LogSocketError(_logger, tag, ex.Message);
        }
    }

    private async Task SendLoopAsync(Subscriber subscriber, WebSocket socket, string tag, CancellationToken ct)
    {
        try
        {
            while (await subscriber.Channel.Reader.WaitToReadAsync(ct))
            {
                while (subscriber.Channel.Reader.TryRead(out var frame))
                {
                    if (frame.Kind == StreamKind.FaultAbort)
                    {
                        LogFaultDisconnect(_logger, tag);
                        socket.Abort();
                        return;
                    }

                    if (_faults.Current.Frozen)
                    {
                        continue;
                    }

                    await SendAsync(socket, frame.Payload, ct);
                }
            }

            if (subscriber.WasEvicted)
            {
                LogEvicted(_logger, tag);
                await CloseAsync(socket, WebSocketCloseStatus.PolicyViolation, "slow consumer", ct);
                return;
            }

            await CloseAsync(socket, WebSocketCloseStatus.NormalClosure, "simulator shutting down", ct);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            LogSendTimedOut(_logger, tag, SendTimeout.TotalSeconds);
            socket.Abort();
        }
        catch (OperationCanceledException)
        {
            socket.Abort();
        }
        catch (WebSocketException ex)
        {
            LogSocketError(_logger, tag, ex.Message);
        }
    }

    private static async Task SendAsync(WebSocket socket, byte[] payload, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(SendTimeout);
        await socket.SendAsync(payload, WebSocketMessageType.Text, endOfMessage: true, timeout.Token);
    }

    private static async Task CloseAsync(WebSocket socket, WebSocketCloseStatus status, string description, CancellationToken ct)
    {
        if (socket.State is not (WebSocketState.Open or WebSocketState.CloseReceived))
        {
            return;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(CloseTimeout);

        try
        {
            await socket.CloseOutputAsync(status, description, timeout.Token);
        }
        catch (Exception ex) when (ex is WebSocketException or InvalidOperationException or OperationCanceledException)
        {
            socket.Abort();
        }
    }
}
