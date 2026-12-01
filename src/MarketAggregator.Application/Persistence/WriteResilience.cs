using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Options;
using Polly;
using Polly.CircuitBreaker;
using Polly.Retry;

namespace MarketAggregator.Application.Persistence;

public static class WriteResilience
{
    public const int MaxRetryAttempts = 100;

    public static ResiliencePipeline Build(
        WriterOptions options,
        IWriteErrorClassifier classifier,
        CircuitBreakerStateProvider stateProvider,
        Action<Exception, TimeSpan> onRetry,
        Action<CircuitState> onCircuitStateChanged)
    {
        static bool IsTransient(IWriteErrorClassifier c, Exception? error)
            => error is not null && error is not BrokenCircuitException && c.IsTransient(error);

        return new ResiliencePipelineBuilder()
            .AddRetry(new RetryStrategyOptions
            {
                ShouldHandle = args => ValueTask.FromResult(IsTransient(classifier, args.Outcome.Exception)),
                BackoffType = DelayBackoffType.Exponential,
                Delay = options.Retry.BaseDelay,
                MaxDelay = options.Retry.MaxDelay,
                MaxRetryAttempts = MaxRetryAttempts,
                UseJitter = options.Retry.UseJitter,
                OnRetry = args =>
                {
                    if (args.Outcome.Exception is { } error)
                    {
                        onRetry(error, args.RetryDelay);
                    }

                    return default;
                },
            })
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
