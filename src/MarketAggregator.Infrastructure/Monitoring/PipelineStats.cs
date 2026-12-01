using System.Diagnostics;
using System.Diagnostics.Metrics;
using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Model;
using MarketAggregator.Core.Options;

namespace MarketAggregator.Infrastructure.Monitoring;

public sealed class PipelineStats : IPipelineStats, IDisposable
{
    public const string MeterName = "MarketAggregator";

    private const string UnknownSource = "(unknown)";
    private const int MaxTagLength = 64;

    private readonly Meter _meter;
    private readonly int _bufferCapacity;

    private long _messagesReceived;
    private long _messagesIgnored;
    private long _messagesRejected;
    private long _ticksExtracted;
    private long _ticksRejected;
    private long _duplicatesInMemory;
    private long _ticksBuffered;
    private long _ticksWritten;
    private long _duplicatesInDatabase;
    private long _ticksPoisoned;
    private long _ticksDropped;
    private long _ticksDroppedBeforeBuffer;

    private int _bufferDepth;
    private int _upcomingInFlight;
    private long _dedupEntries;
    private long _dedupOverflow;
    private int _dbCircuitState;
    private int _writeHeld;

    private readonly Counter<long> _counterMessagesReceived;
    private readonly Counter<long> _counterMessagesIgnored;
    private readonly Counter<long> _counterMessagesRejected;
    private readonly Counter<long> _counterTicksExtracted;
    private readonly Counter<long> _counterTicksRejected;
    private readonly Counter<long> _counterDuplicatesMemory;
    private readonly Counter<long> _counterReconnects;
    private readonly Counter<long> _counterTicksBuffered;
    private readonly Counter<long> _counterTicksWritten;
    private readonly Counter<long> _counterDuplicatesDatabase;
    private readonly Counter<long> _counterTicksPoisoned;
    private readonly Counter<long> _counterTicksDropped;
    private readonly Counter<long> _counterWriteRetries;

    public PipelineStats(AggregatorOptions aggregator)
    {
        ArgumentNullException.ThrowIfNull(aggregator);

        _bufferCapacity = aggregator.Buffer.Capacity * Math.Max(1, aggregator.Sources.Count);

        _meter = new Meter(MeterName);

        _counterMessagesReceived = _meter.CreateCounter<long>("messages.received", "messages", "Transport messages received, per source");
        _counterMessagesIgnored = _meter.CreateCounter<long>("messages.ignored", "messages", "Service messages parsed as not a quote");
        _counterMessagesRejected = _meter.CreateCounter<long>("messages.rejected", "messages", "Messages rejected during parsing");
        _counterTicksExtracted = _meter.CreateCounter<long>("ticks.extracted", "ticks", "Quotes extracted by parsers");
        _counterTicksRejected = _meter.CreateCounter<long>("ticks.rejected", "ticks", "Quotes rejected by the validator");
        _counterDuplicatesMemory = _meter.CreateCounter<long>("ticks.duplicates.memory", "ticks", "Duplicates dropped by the dedup window (L1)");
        _counterReconnects = _meter.CreateCounter<long>("sources.reconnects", "events", "Source reconnects");
        _counterTicksBuffered = _meter.CreateCounter<long>("ticks.buffered", "ticks", "Accepted into the buffer");
        _counterTicksWritten = _meter.CreateCounter<long>("ticks.written", "ticks", "Written to the database");
        _counterDuplicatesDatabase = _meter.CreateCounter<long>("ticks.duplicates.database", "ticks", "Duplicates filtered by the database key (L2)");
        _counterTicksPoisoned = _meter.CreateCounter<long>("ticks.poisoned", "ticks", "Dropped by a permanent write error (database poison)");
        _counterTicksDropped = _meter.CreateCounter<long>("ticks.dropped", "ticks", "Lost with an explicit count, by reason");
        _counterWriteRetries = _meter.CreateCounter<long>("writes.retries", "events", "Batch write retries");

        CreateGauges();
    }

    public void MessageReceived(string source)
    {
        Interlocked.Increment(ref _messagesReceived);
        _counterMessagesReceived.Add(1, SourceTag(source));
    }

    public void MessageIgnored(string source, string? messageType)
    {
        Interlocked.Increment(ref _messagesIgnored);
        _counterMessagesIgnored.Add(1, new TagList { { TagKeys.Source, Normalize(source) }, { "message_type", NormalizeTag(messageType) } });
    }

    public void MessageRejected(string source, RejectReason reason)
    {
        Interlocked.Increment(ref _messagesRejected);
        _counterMessagesRejected.Add(1, new TagList { { TagKeys.Source, Normalize(source) }, { TagKeys.Reason, reason.ToMetricTag() } });
    }

    public void TicksExtracted(string source, int count)
    {
        if (count <= 0)
        {
            return;
        }

        Interlocked.Add(ref _ticksExtracted, count);
        _counterTicksExtracted.Add(count, SourceTag(source));
    }

    public void TickRejected(string source, RejectReason reason, int count = 1)
    {
        if (count <= 0)
        {
            return;
        }

        Interlocked.Add(ref _ticksRejected, count);
        _counterTicksRejected.Add(count, new TagList { { TagKeys.Source, Normalize(source) }, { TagKeys.Reason, reason.ToMetricTag() } });
    }

    public void DuplicateInMemory(string source)
    {
        Interlocked.Increment(ref _duplicatesInMemory);
        _counterDuplicatesMemory.Add(1, SourceTag(source));
    }

    public void TickBuffered(long count = 1)
    {
        if (count <= 0)
        {
            return;
        }

        Interlocked.Add(ref _ticksBuffered, count);
        _counterTicksBuffered.Add(count);
    }

    public void TickWritten(long count)
    {
        if (count <= 0)
        {
            return;
        }

        Interlocked.Add(ref _ticksWritten, count);
        _counterTicksWritten.Add(count);
    }

    public void DuplicateInDatabase(long count)
    {
        if (count <= 0)
        {
            return;
        }

        Interlocked.Add(ref _duplicatesInDatabase, count);
        _counterDuplicatesDatabase.Add(count);
    }

    public void TickPoisoned(long count)
    {
        if (count <= 0)
        {
            return;
        }

        Interlocked.Add(ref _ticksPoisoned, count);
        _counterTicksPoisoned.Add(count);
    }

    public void TickDropped(RejectReason reason, long count, string? source = null)
    {
        if (count <= 0)
        {
            return;
        }

        Interlocked.Add(ref _ticksDropped, count);
        _counterTicksDropped.Add(count, new TagList { { TagKeys.Reason, reason.ToMetricTag() }, { TagKeys.Source, Normalize(source) } });
    }

    public void TickDroppedBeforeBuffer(RejectReason reason, long count, string? source)
    {
        if (count <= 0)
        {
            return;
        }

        TickDropped(reason, count, source);
        Interlocked.Add(ref _ticksDroppedBeforeBuffer, count);
    }

    public void SetBufferDepth(int depth)
    {
        Volatile.Write(ref _bufferDepth, Math.Max(0, depth));
    }

    public void SetUpcomingInFlight(int count)
    {
        Volatile.Write(ref _upcomingInFlight, Math.Max(0, count));
    }

    public void SetDedupCounts(long entries, long overflow)
    {
        Interlocked.Exchange(ref _dedupEntries, Math.Max(0, entries));
        Interlocked.Exchange(ref _dedupOverflow, Math.Max(0, overflow));
    }

    public void WriteRetried(int count = 1)
    {
        if (count <= 0)
        {
            return;
        }

        _counterWriteRetries.Add(count);
    }

    public void Reconnected(string source)
    {
        _counterReconnects.Add(1, SourceTag(source));
    }

    public void SetDbCircuitState(DbCircuitState state)
    {
        Volatile.Write(ref _dbCircuitState, (int)state);
    }

    public void SetWriteHeld(bool held)
    {
        Volatile.Write(ref _writeHeld, held ? 1 : 0);
    }

    public PipelineStatsSnapshot Snapshot()
        => new()
        {
            MessagesReceived = Interlocked.Read(ref _messagesReceived),
            MessagesIgnored = Interlocked.Read(ref _messagesIgnored),
            MessagesRejected = Interlocked.Read(ref _messagesRejected),
            TicksExtracted = Interlocked.Read(ref _ticksExtracted),
            TicksRejected = Interlocked.Read(ref _ticksRejected),
            DuplicatesInMemory = Interlocked.Read(ref _duplicatesInMemory),
            TicksBuffered = Interlocked.Read(ref _ticksBuffered),
            TicksWritten = Interlocked.Read(ref _ticksWritten),
            DuplicatesInDatabase = Interlocked.Read(ref _duplicatesInDatabase),
            TicksPoisoned = Interlocked.Read(ref _ticksPoisoned),
            TicksDropped = Interlocked.Read(ref _ticksDropped),
            TicksDroppedBeforeBuffer = Interlocked.Read(ref _ticksDroppedBeforeBuffer),
            BufferDepth = Volatile.Read(ref _bufferDepth),
            BufferCapacity = _bufferCapacity,
            UpcomingInFlight = Volatile.Read(ref _upcomingInFlight),
            DbCircuitState = (DbCircuitState)Volatile.Read(ref _dbCircuitState),
        };

    public void Dispose() => _meter.Dispose();

    private void CreateGauges()
    {
        _meter.CreateObservableGauge("buffer.depth", () => Volatile.Read(ref _bufferDepth), "ticks", "Total depth of the source buffers");
        _meter.CreateObservableGauge("buffer.capacity", () => _bufferCapacity, "ticks", "Total buffer capacity");
        _meter.CreateObservableGauge("writes.inflight", () => Volatile.Read(ref _upcomingInFlight), "ticks", "Ticks in the batch being written");
        _meter.CreateObservableGauge("dedup.entries", () => Interlocked.Read(ref _dedupEntries), "ticks", "Entries in the dedup window");
        _meter.CreateObservableGauge("dedup.overflow", () => Interlocked.Read(ref _dedupOverflow), "events", "Fail-open dedup window skips");
        _meter.CreateObservableGauge("db.circuit_state", () => Volatile.Read(ref _dbCircuitState), null, "Database circuit breaker state: 0 closed, 1 open, 2 half-open");
        _meter.CreateObservableGauge("writes.held", () => Volatile.Read(ref _writeHeld), null, "Writer has an unconfirmed batch (1) or not (0)");
    }

    private static string Normalize(string? source)
    {
        if (string.IsNullOrWhiteSpace(source))
        {
            return UnknownSource;
        }

        return source.Length <= MaxTagLength ? source : source[..MaxTagLength];
    }

    private static string NormalizeTag(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "(none)";
        }

        return value.Length <= MaxTagLength ? value : value[..MaxTagLength];
    }

    private static KeyValuePair<string, object?> SourceTag(string? source)
        => new(TagKeys.Source, Normalize(source));

    private static class TagKeys
    {
        public const string Source = "source";
        public const string Reason = "reason";
    }
}
