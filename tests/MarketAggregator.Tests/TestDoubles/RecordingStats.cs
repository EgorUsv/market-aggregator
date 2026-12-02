using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Model;

namespace MarketAggregator.Tests.TestDoubles;

public sealed class RecordingStats : IPipelineStats
{
    private long _messagesReceived;
    private long _messagesIgnored;
    private long _messagesRejected;
    private long _extracted;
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

    public long MessagesReceived => Interlocked.Read(ref _messagesReceived);

    public long MessagesIgnored => Interlocked.Read(ref _messagesIgnored);

    public long MessagesRejected => Interlocked.Read(ref _messagesRejected);

    public long Extracted => Interlocked.Read(ref _extracted);

    public long TicksRejected => Interlocked.Read(ref _ticksRejected);

    public long DuplicatesInMemory => Interlocked.Read(ref _duplicatesInMemory);

    public long TicksBuffered => Interlocked.Read(ref _ticksBuffered);

    public long TicksWritten => Interlocked.Read(ref _ticksWritten);

    public long DuplicatesInDatabase => Interlocked.Read(ref _duplicatesInDatabase);

    public long TicksPoisoned => Interlocked.Read(ref _ticksPoisoned);

    public long TicksDropped => Interlocked.Read(ref _ticksDropped);

    public long TicksDroppedBeforeBuffer => Interlocked.Read(ref _ticksDroppedBeforeBuffer);

    public long WriteRetries => Interlocked.Read(ref _writeRetries);

    public long Reconnects => Interlocked.Read(ref _reconnects);

    public int BufferDepth => Volatile.Read(ref _bufferDepth);

    public int UpcomingInFlight => Volatile.Read(ref _upcomingInFlight);

    public long DedupEntries => Interlocked.Read(ref _dedupEntries);

    public long DedupOverflow => Interlocked.Read(ref _dedupOverflow);

    public DbCircuitState DbCircuitState => (DbCircuitState)Volatile.Read(ref _dbCircuitState);

    public bool WriteHeld => Volatile.Read(ref _writeHeld) != 0;

    public void MessageReceived(string source) => Interlocked.Increment(ref _messagesReceived);

    public void MessageIgnored(string source, string? messageType) => Interlocked.Increment(ref _messagesIgnored);

    public void MessageRejected(string source, RejectReason reason) => Interlocked.Increment(ref _messagesRejected);

    public void TicksExtracted(string source, int count) => Interlocked.Add(ref _extracted, count);

    public void TickRejected(string source, RejectReason reason, int count = 1) => Interlocked.Add(ref _ticksRejected, count);

    public void DuplicateInMemory(string source) => Interlocked.Increment(ref _duplicatesInMemory);

    public void TickBuffered(long count = 1) => Interlocked.Add(ref _ticksBuffered, count);

    public void TickWritten(long count) => Interlocked.Add(ref _ticksWritten, count);

    public void DuplicateInDatabase(long count) => Interlocked.Add(ref _duplicatesInDatabase, count);

    public void TickPoisoned(long count) => Interlocked.Add(ref _ticksPoisoned, count);

    public void TickDropped(RejectReason reason, long count, string? source = null) => Interlocked.Add(ref _ticksDropped, count);

    public void TickDroppedBeforeBuffer(RejectReason reason, long count, string? source)
    {
        Interlocked.Add(ref _ticksDropped, count);
        Interlocked.Add(ref _ticksDroppedBeforeBuffer, count);
    }

    public void SetBufferDepth(int depth) => Volatile.Write(ref _bufferDepth, depth);

    public void SetUpcomingInFlight(int count) => Volatile.Write(ref _upcomingInFlight, count);

    public void SetDedupCounts(long entries, long overflow)
    {
        Interlocked.Exchange(ref _dedupEntries, entries);
        Interlocked.Exchange(ref _dedupOverflow, overflow);
    }

    public void WriteRetried(int count = 1) => Interlocked.Add(ref _writeRetries, count);

    public void Reconnected(string source) => Interlocked.Increment(ref _reconnects);

    public void SetDbCircuitState(DbCircuitState state) => Volatile.Write(ref _dbCircuitState, (int)state);

    public void SetWriteHeld(bool held) => Volatile.Write(ref _writeHeld, held ? 1 : 0);

    public PipelineStatsSnapshot Snapshot() => new()
    {
        MessagesReceived = MessagesReceived,
        MessagesIgnored = MessagesIgnored,
        MessagesRejected = MessagesRejected,
        TicksExtracted = Extracted,
        TicksRejected = TicksRejected,
        DuplicatesInMemory = DuplicatesInMemory,
        TicksBuffered = TicksBuffered,
        TicksWritten = TicksWritten,
        DuplicatesInDatabase = DuplicatesInDatabase,
        TicksPoisoned = TicksPoisoned,
        TicksDropped = TicksDropped,
        TicksDroppedBeforeBuffer = TicksDroppedBeforeBuffer,
        WriteRetries = WriteRetries,
        Reconnects = Reconnects,
        BufferDepth = BufferDepth,
        UpcomingInFlight = UpcomingInFlight,
        DbCircuitState = DbCircuitState,
    };
}
