using System.Collections.Concurrent;
using System.Threading.Channels;
using MarketAggregator.Simulator.Generation;

namespace MarketAggregator.Simulator.Streaming;

public sealed class Subscriber
{
    private int _evicted;

    public Subscriber(Guid id, string? remoteIp, Channel<PublishedMessage> channel)
    {
        Id = id;
        Tag = id.ToString("N")[..8];
        RemoteIp = remoteIp;
        Channel = channel;
    }

    public Guid Id { get; }

    public string Tag { get; }

    public string? RemoteIp { get; }

    public Channel<PublishedMessage> Channel { get; }

    public bool WasEvicted => Volatile.Read(ref _evicted) == 1;

    public bool TryMarkEvicted() => Interlocked.Exchange(ref _evicted, 1) == 0;
}

public sealed partial class SubscriberRegistry
{
    [LoggerMessage(EventId = 20, Level = LogLevel.Information, Message = "Subscriber {Tag} connected from {RemoteIp}, replayed {Replayed} recent frames")]
    private static partial void LogConnected(ILogger logger, string tag, string? remoteIp, int replayed);

    [LoggerMessage(EventId = 21, Level = LogLevel.Information, Message = "Subscriber {Tag} unregistered")]
    private static partial void LogUnregistered(ILogger logger, string tag);

    [LoggerMessage(EventId = 22, Level = LogLevel.Warning, Message = "Subscriber {Tag} ({RemoteIp}) cannot keep up: queue of {Capacity} is full, closing the connection")]
    private static partial void LogSlowSubscriberDropped(ILogger logger, string tag, string? remoteIp, int capacity);

    [LoggerMessage(EventId = 23, Level = LogLevel.Warning, Message = "Disconnect fault ({Kind}) delivered to {Count} subscriber(s)")]
    private static partial void LogFaultBroadcast(ILogger logger, string kind, int count);

    private readonly ConcurrentDictionary<Guid, Subscriber> _subscribers = new();
    private readonly int _capacity;
    private readonly ILogger<SubscriberRegistry> _logger;

    public SubscriberRegistry(SimulatorOptions options, ILogger<SubscriberRegistry> logger)
    {
        _capacity = options.PerClientQueueCapacity;
        _logger = logger;
    }

    public Subscriber Connect(string? remoteIp, IReadOnlyList<PublishedMessage>? replay = null)
    {
        var channel = Channel.CreateBounded<PublishedMessage>(new BoundedChannelOptions(_capacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false
        });

        var replayed = 0;
        foreach (var message in replay ?? [])
        {
            if (!channel.Writer.TryWrite(message))
            {
                break;
            }

            replayed++;
        }

        var subscriber = new Subscriber(Guid.NewGuid(), remoteIp, channel);
        _subscribers[subscriber.Id] = subscriber;
        LogConnected(_logger, subscriber.Tag, remoteIp, replayed);
        return subscriber;
    }

    public void Disconnect(Guid id)
    {
        if (!_subscribers.TryRemove(id, out var subscriber))
        {
            return;
        }

        subscriber.Channel.Writer.TryComplete();
        LogUnregistered(_logger, subscriber.Tag);
    }

    public void Broadcast(PublishedMessage message)
    {
        foreach (var subscriber in _subscribers.Values)
        {
            if (!subscriber.Channel.Writer.TryWrite(message))
            {
                EvictSlowSubscriber(subscriber);
            }
        }
    }

    public int BroadcastFault(StreamKind kind)
    {
        var delivered = 0;
        foreach (var subscriber in _subscribers.Values)
        {
            if (subscriber.Channel.Writer.TryWrite(PublishedMessage.Control(kind)))
            {
                delivered++;
            }
            else
            {
                EvictSlowSubscriber(subscriber);
            }
        }

        LogFaultBroadcast(_logger, kind.ToString(), delivered);
        return delivered;
    }

    private void EvictSlowSubscriber(Subscriber subscriber)
    {
        if (!_subscribers.TryRemove(subscriber.Id, out _) || !subscriber.TryMarkEvicted())
        {
            return;
        }

        subscriber.Channel.Writer.TryComplete();
        LogSlowSubscriberDropped(_logger, subscriber.Tag, subscriber.RemoteIp, _capacity);
    }
}
