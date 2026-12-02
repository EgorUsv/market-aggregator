using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Model;
using MarketAggregator.Tests.Support;
using MarketAggregator.Tests.TestDoubles;

namespace MarketAggregator.Tests.Ingestion;

public sealed class PipelineFailureScenarioTests
{
    [Fact]
    public async Task Frames_replayed_after_a_reconnect_are_filtered_as_duplicates()
    {
        var now = DateTimeOffset.UtcNow;

        var first = new ScriptedConnection();
        first.EnqueueText(PipelineHarness.AlphaJson(now, 1m));
        first.EnqueueText(PipelineHarness.AlphaJson(now.AddMilliseconds(1), 2m));
        first.Complete();

        var second = new ScriptedConnection();
        second.EnqueueText(PipelineHarness.AlphaJson(now.AddMilliseconds(1), 2m));
        second.EnqueueText(PipelineHarness.AlphaJson(now.AddMilliseconds(2), 3m));

        var stats = new RecordingStats();
        var repository = new CollectingTickRepository();
        var pipeline = PipelineHarness.Build(
            PipelineHarness.Options("alpha"),
            new ScriptedConnectionFactory().Add("alpha", first, second),
            repository,
            stats);

        pipeline.Start();
        try
        {
            await TestHelpers.WaitUntilAsync(
                () => repository.Count >= 3 && stats.DuplicatesInMemory >= 1,
                TimeSpan.FromSeconds(10),
                TestContext.Current.CancellationToken);
        }
        finally
        {
            await PipelineHarness.StopWithinAsync(pipeline, TimeSpan.FromSeconds(15));
        }

        Assert.Equal([1m, 2m, 3m], repository.Snapshot().Select(static t => t.Price).Order());
        Assert.Equal(1, stats.DuplicatesInMemory);
        Assert.True(stats.Reconnects >= 1);
    }

    [Fact]
    public async Task Graceful_shutdown_drains_every_accepted_tick_into_the_database()
    {
        const int total = 60;
        var now = DateTimeOffset.UtcNow;

        var connection = new ScriptedConnection();
        for (var n = 1; n <= total; n++)
        {
            connection.EnqueueText(PipelineHarness.AlphaJson(now.AddMilliseconds(n), n));
        }

        var stats = new RecordingStats();
        var repository = new SlowRepository(TimeSpan.FromMilliseconds(20));
        var options = PipelineHarness.Options("alpha");
        options.Writer.BatchSize = 5;
        options.Writer.Linger = TimeSpan.FromMilliseconds(5);

        var pipeline = PipelineHarness.Build(
            options,
            new ScriptedConnectionFactory().Add("alpha", connection),
            repository,
            stats);

        pipeline.Start();
        await TestHelpers.WaitUntilAsync(() => stats.TicksBuffered == total, TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.True(repository.Count < total, $"the writer was expected to lag behind, but wrote {repository.Count}");

        await PipelineHarness.StopWithinAsync(pipeline, TimeSpan.FromSeconds(20));

        Assert.Equal(total, repository.Count);
        Assert.Equal(0, stats.TicksDropped);
        Assert.Equal(0, pipeline.Stats.Unaccounted);
    }

    [Fact]
    public async Task Crashed_writer_is_restarted_and_writes_the_batch_it_was_holding()
    {
        var now = DateTimeOffset.UtcNow;
        var connection = new ScriptedConnection();
        connection.EnqueueText(PipelineHarness.AlphaJson(now, 1m));
        connection.EnqueueText(PipelineHarness.AlphaJson(now.AddMilliseconds(1), 2m));

        var recording = new RecordingStats();
        var stats = new FailOnceStats(recording);
        var repository = new CollectingTickRepository();
        var pipeline = PipelineHarness.Build(
            PipelineHarness.Options("alpha"),
            new ScriptedConnectionFactory().Add("alpha", connection),
            repository,
            stats);

        pipeline.Start();
        try
        {
            await TestHelpers.WaitUntilAsync(() => repository.Count >= 2, TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        }
        finally
        {
            await PipelineHarness.StopWithinAsync(pipeline, TimeSpan.FromSeconds(15));
        }

        Assert.True(stats.Failed, "the writer crash was not triggered");
        Assert.Equal([1m, 2m], repository.Snapshot().Select(static t => t.Price).Order());
        Assert.Equal(0, recording.TicksDropped);
        Assert.Equal(0, pipeline.Stats.Unaccounted);
    }

    private sealed class SlowRepository(TimeSpan delay) : ITickRepository
    {
        private int _count;

        public int Count => Volatile.Read(ref _count);

        public async Task<int> InsertBatchAsync(IReadOnlyList<Tick> ticks, CancellationToken ct = default)
        {
            await Task.Delay(delay, ct);
            Interlocked.Add(ref _count, ticks.Count);
            return ticks.Count;
        }
    }

    private sealed class FailOnceStats(RecordingStats inner) : IPipelineStats
    {
        private int _failed;

        public bool Failed => Volatile.Read(ref _failed) == 1;

        public void SetWriteHeld(bool held)
        {
            if (held && Interlocked.Exchange(ref _failed, 1) == 0)
            {
                throw new InvalidOperationException("simulated writer crash");
            }

            inner.SetWriteHeld(held);
        }

        public void MessageReceived(string source) => inner.MessageReceived(source);

        public void MessageIgnored(string source, string? messageType) => inner.MessageIgnored(source, messageType);

        public void MessageRejected(string source, RejectReason reason) => inner.MessageRejected(source, reason);

        public void TicksExtracted(string source, int count) => inner.TicksExtracted(source, count);

        public void TickRejected(string source, RejectReason reason, int count = 1) => inner.TickRejected(source, reason, count);

        public void DuplicateInMemory(string source) => inner.DuplicateInMemory(source);

        public void TickBuffered(long count = 1) => inner.TickBuffered(count);

        public void TickWritten(long count) => inner.TickWritten(count);

        public void DuplicateInDatabase(long count) => inner.DuplicateInDatabase(count);

        public void TickPoisoned(long count) => inner.TickPoisoned(count);

        public void TickDropped(RejectReason reason, long count, string? source = null) => inner.TickDropped(reason, count, source);

        public void TickDroppedBeforeBuffer(RejectReason reason, long count, string? source) => inner.TickDroppedBeforeBuffer(reason, count, source);

        public void SetBufferDepth(int depth) => inner.SetBufferDepth(depth);

        public void SetUpcomingInFlight(int count) => inner.SetUpcomingInFlight(count);

        public void SetDedupCounts(long entries, long overflow) => inner.SetDedupCounts(entries, overflow);

        public void WriteRetried(int count = 1) => inner.WriteRetried(count);

        public void Reconnected(string source) => inner.Reconnected(source);

        public void SetDbCircuitState(DbCircuitState state) => inner.SetDbCircuitState(state);

        public PipelineStatsSnapshot Snapshot() => inner.Snapshot();
    }
}
