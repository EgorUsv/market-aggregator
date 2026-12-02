using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Model;
using MarketAggregator.Core.Options;

namespace MarketAggregator.Infrastructure.Monitoring;

public sealed class PipelineStats : IPipelineStats
{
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
    private long _writeRetries;
    private long _reconnects;

    private int _bufferDepth;
    private int _upcomingInFlight;
    private long _dedupEntries;
    private long _dedupOverflow;
    private int _dbCircuitState;
    private int _writeHeld;

    public PipelineStats(AggregatorOptions aggregator)
    {
        ArgumentNullException.ThrowIfNull(aggregator);

        _bufferCapacity = aggregator.Buffer.Capacity * Math.Max(1, aggregator.Sources.Count);
    }

    public void MessageReceived(string source) => Interlocked.Increment(ref _messagesReceived);

    public void MessageIgnored(string source, string? messageType) => Interlocked.Increment(ref _messagesIgnored);

    public void MessageRejected(string source, RejectReason reason) => Interlocked.Increment(ref _messagesRejected);

    public void TicksExtracted(string source, int count) => AddPositive(ref _ticksExtracted, count);

    public void TickRejected(string source, RejectReason reason, int count = 1) => AddPositive(ref _ticksRejected, count);

    public void DuplicateInMemory(string source) => Interlocked.Increment(ref _duplicatesInMemory);

    public void TickBuffered(long count = 1) => AddPositive(ref _ticksBuffered, count);

    public void TickWritten(long count) => AddPositive(ref _ticksWritten, count);

    public void DuplicateInDatabase(long count) => AddPositive(ref _duplicatesInDatabase, count);

    public void TickPoisoned(long count) => AddPositive(ref _ticksPoisoned, count);

    public void TickDropped(RejectReason reason, long count, string? source = null) => AddPositive(ref _ticksDropped, count);

    public void TickDroppedBeforeBuffer(RejectReason reason, long count, string? source)
    {
        if (count <= 0)
        {
            return;
        }

        TickDropped(reason, count, source);
        Interlocked.Add(ref _ticksDroppedBeforeBuffer, count);
    }

    public void SetBufferDepth(int depth) => Volatile.Write(ref _bufferDepth, Math.Max(0, depth));

    public void SetUpcomingInFlight(int count) => Volatile.Write(ref _upcomingInFlight, Math.Max(0, count));

    public void SetDedupCounts(long entries, long overflow)
    {
        Interlocked.Exchange(ref _dedupEntries, Math.Max(0, entries));
        Interlocked.Exchange(ref _dedupOverflow, Math.Max(0, overflow));
    }

    public void WriteRetried(int count = 1) => AddPositive(ref _writeRetries, count);

    public void Reconnected(string source) => Interlocked.Increment(ref _reconnects);

    public void SetDbCircuitState(DbCircuitState state) => Volatile.Write(ref _dbCircuitState, (int)state);

    public void SetWriteHeld(bool held) => Volatile.Write(ref _writeHeld, held ? 1 : 0);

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
            WriteRetries = Interlocked.Read(ref _writeRetries),
            Reconnects = Interlocked.Read(ref _reconnects),
            BufferDepth = Volatile.Read(ref _bufferDepth),
            BufferCapacity = _bufferCapacity,
            UpcomingInFlight = Volatile.Read(ref _upcomingInFlight),
            DedupEntries = Interlocked.Read(ref _dedupEntries),
            DedupOverflow = Interlocked.Read(ref _dedupOverflow),
            WriteHeld = Volatile.Read(ref _writeHeld) != 0,
            DbCircuitState = (DbCircuitState)Volatile.Read(ref _dbCircuitState),
        };

    private static void AddPositive(ref long counter, long count)
    {
        if (count > 0)
        {
            Interlocked.Add(ref counter, count);
        }
    }
}
