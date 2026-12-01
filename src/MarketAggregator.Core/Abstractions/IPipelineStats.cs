using MarketAggregator.Core.Model;

namespace MarketAggregator.Core.Abstractions;

public interface IPipelineStats
{
    void MessageReceived(string source);

    void MessageIgnored(string source, string? messageType);

    void MessageRejected(string source, RejectReason reason);

    void TicksExtracted(string source, int count);

    void TickRejected(string source, RejectReason reason, int count = 1);

    void DuplicateInMemory(string source);

    void TickBuffered(long count = 1);

    void TickWritten(long count);

    void DuplicateInDatabase(long count);

    void TickPoisoned(long count);

    void TickDropped(RejectReason reason, long count, string? source = null);

    void TickDroppedBeforeBuffer(RejectReason reason, long count, string? source);

    void SetBufferDepth(int depth);

    void SetUpcomingInFlight(int count);

    void SetDedupCounts(long entries, long overflow);

    void WriteRetried(int count = 1);

    void Reconnected(string source);

    void SetDbCircuitState(DbCircuitState state);

    void SetWriteHeld(bool held);

    PipelineStatsSnapshot Snapshot();
}
