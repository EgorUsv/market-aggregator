namespace MarketAggregator.Worker.Observability;

public static class StatsEndpoints
{
    public const string StatsPath = "/stats";

    public static IEndpointRouteBuilder MapStatsEndpoints(this IEndpointRouteBuilder routes)
    {
        routes.MapGet(StatsPath, static (PulseReporter pulse) => TypedResults.Ok(pulse.Capture()))
            .WithName("GetStats")
            .WithSummary("Pipeline pulse")
            .WithDescription("The same metrics that are written to the [PULSE] logs.")
            .Produces<PulseReport>();

        return routes;
    }
}
