using MarketAggregator.Simulator.Formats;
using MarketAggregator.Simulator.Generation;
using MarketAggregator.Simulator.Streaming;

namespace MarketAggregator.Simulator.Faults;

public static class ChaosEndpoints
{
    private const int MaxTicksPerSecond = 200_000;
    private const int MaxFreezeSeconds = 3_600;
    private const int MaxDuplicates = 1_000;
    private const int MaxMalformed = 100;

    public static IEndpointRouteBuilder MapChaosEndpoints(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/chaos/rate", Rate)
            .WithSummary("Change the tick generation rate")
            .WithDescription("Sets how many ticks per second this exchange emits and starts the stream if it is idle; 0 stops the stream until a positive rate is set.");

        routes.MapPost("/chaos/disconnect", Disconnect)
            .WithSummary("Abort the active WebSocket")
            .WithDescription("Force-aborts every connected socket with WebSocket.Abort(); the aggregator has to reconnect with backoff without touching the other sources.");

        routes.MapPost("/chaos/freeze", Freeze)
            .WithSummary("Pause sending without closing the socket")
            .WithDescription("Stops sending frames for the given number of seconds while the socket stays open; the aggregator has to notice the idle timeout.");

        routes.MapPost("/chaos/duplicate", Duplicate)
            .WithSummary("Resend the last ticks")
            .WithDescription("Broadcasts the last N published frames again, which the aggregator has to drop as duplicates.");

        routes.MapPost("/chaos/malformed", Malformed)
            .WithSummary("Send broken messages")
            .WithDescription("Sends N broken messages in rotation: invalid JSON syntax, a negative price and an empty ticker.");

        return routes;
    }

    private static IResult Rate(int? tps, FaultStateStore faults)
    {
        if (tps is not { } value || value is < 0 or > MaxTicksPerSecond)
        {
            return Results.BadRequest(new { error = $"tps must be between 0 and {MaxTicksPerSecond}" });
        }

        var state = faults.Apply(current => current with { TicksPerSecond = value });
        return Results.Ok(new { ticksPerSecond = state.TicksPerSecond });
    }

    private static IResult Disconnect(SubscriberRegistry registry)
        => Results.Ok(new { aborted = registry.BroadcastFault(StreamKind.FaultAbort) });

    private static IResult Freeze(int? seconds, FaultStateStore faults)
    {
        if (seconds is not { } value || value is < 1 or > MaxFreezeSeconds)
        {
            return Results.BadRequest(new { error = $"seconds must be between 1 and {MaxFreezeSeconds}" });
        }

        var until = DateTimeOffset.UtcNow.AddSeconds(value);
        faults.Apply(current => current with { FrozenUntil = until });
        return Results.Ok(new { frozenForSeconds = value, frozenUntil = until });
    }

    private static IResult Duplicate(int? count, RecentQuotesRing ring, SubscriberRegistry registry)
    {
        if (count is not { } value || value is < 1 or > MaxDuplicates)
        {
            return Results.BadRequest(new { error = $"count must be between 1 and {MaxDuplicates}" });
        }

        var frames = new List<PublishedMessage>(Math.Min(value, ring.Capacity));
        ring.CopyLatest(frames, value);

        var tickCount = 0;
        foreach (var frame in frames)
        {
            registry.Broadcast(frame);
            tickCount += frame.Quotes.Count;
        }

        return Results.Ok(new { resent = tickCount });
    }

    private static IResult Malformed(int? count, RecentQuotesRing ring, SubscriberRegistry registry, MalformedMessageFactory malformed)
    {
        if (count is not { } value || value is < 1 or > MaxMalformed)
        {
            return Results.BadRequest(new { error = $"count must be between 1 and {MaxMalformed}" });
        }

        var latest = new List<PublishedMessage>(1);
        ring.CopyLatest(latest, 1);

        if (latest.Count == 0)
        {
            return Results.Conflict(new { error = "no quotes published yet, call /chaos/rate first" });
        }

        MalformedKind[] kinds = [MalformedKind.InvalidSyntax, MalformedKind.NegativePrice, MalformedKind.EmptyTicker];

        var rejectedCount = 0;
        for (var i = 0; i < value; i++)
        {
            var payload = malformed.Create(latest[0], kinds[i % kinds.Length]);
            registry.Broadcast(new PublishedMessage(payload, []));

            rejectedCount += kinds[i % kinds.Length] switch
            {
                MalformedKind.InvalidSyntax => 1,
                MalformedKind.NegativePrice => latest[0].Quotes.Count,
                MalformedKind.EmptyTicker => latest[0].Quotes.Count,
                _ => 1
            };
        }

        return Results.Ok(new { sent = rejectedCount });
    }
}
