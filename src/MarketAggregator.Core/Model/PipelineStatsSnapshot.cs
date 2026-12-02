namespace MarketAggregator.Core.Model;

public sealed record PipelineStatsSnapshot
{
    public long MessagesReceived { get; init; }

    public long MessagesIgnored { get; init; }

    public long MessagesRejected { get; init; }

    public long TicksExtracted { get; init; }

    public long TicksRejected { get; init; }

    public long DuplicatesInMemory { get; init; }

    public long TicksBuffered { get; init; }

    public long TicksWritten { get; init; }

    public long DuplicatesInDatabase { get; init; }

    public long TicksPoisoned { get; init; }

    public long TicksDropped { get; init; }

    public long TicksDroppedBeforeBuffer { get; init; }

    public long WriteRetries { get; init; }

    public long Reconnects { get; init; }

    public long DedupEntries { get; init; }

    public long DedupOverflow { get; init; }

    public bool WriteHeld { get; init; }

    public int BufferDepth { get; init; }

    public int BufferCapacity { get; init; }

    public int UpcomingInFlight { get; init; }

    public DbCircuitState DbCircuitState { get; init; } = DbCircuitState.Closed;

    public IReadOnlyList<BufferStatus> Buffers { get; init; } = [];

    public long Unaccounted
        => TicksBuffered + TicksDroppedBeforeBuffer
           - (TicksWritten + DuplicatesInDatabase + TicksPoisoned + TicksDropped
              + BufferDepth + UpcomingInFlight);

    public override string ToString()
        => $"recv={MessagesReceived} ign={MessagesIgnored} msgrej={MessagesRejected} ext={TicksExtracted} " +
           $"rej={TicksRejected} dupMem={DuplicatesInMemory} buf={BufferDepth}/{BufferCapacity} " +
           $"written={TicksWritten} dupDb={DuplicatesInDatabase} poisoned={TicksPoisoned} " +
           $"dropped={TicksDropped} retries={WriteRetries} reconnects={Reconnects} unaccounted={Unaccounted}";
}
