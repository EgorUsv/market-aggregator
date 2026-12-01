using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Options;
using Polly;
using Polly.CircuitBreaker;

namespace MarketAggregator.Application.Persistence;

public static class WriteResilience
{
    public static ResiliencePipeline Build(
        WriterOptions options,
        IWriteErrorClassifier classifier,
        CircuitBreakerStateProvider stateProvider,
        Action<CircuitState> onCircuitStateChanged)
    {
        static bool IsTransient(IWriteErrorClassifier c, Exception? error)
            => error is not null && error is not BrokenCircuitException && c.IsTransient(error);

        return new ResiliencePipelineBuilder()
            .AddCircuitBreaker(new CircuitBreakerStrategyOptions
            {
                ShouldHandle = args => ValueTask.FromResult(IsTransient(classifier, args.Outcome.Exception)),
                FailureRatio = options.CircuitBreaker.FailureRatio,
                MinimumThroughput = options.CircuitBreaker.MinimumThroughput,
                SamplingDuration = options.CircuitBreaker.SamplingDuration,
                BreakDuration = options.CircuitBreaker.BreakDuration,
                StateProvider = stateProvider,
                OnOpened = args =>
                {
                    onCircuitStateChanged(CircuitState.Open);
                    return default;
                },
                OnClosed = args =>
                {
                    onCircuitStateChanged(CircuitState.Closed);
                    return default;
                },
                OnHalfOpened = args =>
                {
                    onCircuitStateChanged(CircuitState.HalfOpen);
                    return default;
                },
            })
            .AddTimeout(options.AttemptTimeout)
            .Build();
    }
}
