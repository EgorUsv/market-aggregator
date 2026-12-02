using MarketAggregator.Core.Abstractions;
using MarketAggregator.Core.Options;
using Polly;
using Polly.CircuitBreaker;
using Polly.Retry;

namespace MarketAggregator.Application.Persistence;

public static class WriteResilience
{
    public static ResiliencePipeline Build(
        WriterOptions options,
        IWriteErrorClassifier classifier,
        CircuitBreakerStateProvider stateProvider,
        Action<CircuitState> onCircuitStateChanged,
        Func<OnRetryArguments<object>, ValueTask> onRetry,
        TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(classifier);

        return new ResiliencePipelineBuilder { TimeProvider = timeProvider }
            .AddRetry(new RetryStrategyOptions
            {
                ShouldHandle = args => ValueTask.FromResult(ShouldRetry(classifier, args.Outcome.Exception, args.Context.CancellationToken)),
                BackoffType = DelayBackoffType.Exponential,
                Delay = options.Retry.BaseDelay,
                MaxDelay = options.Retry.MaxDelay,
                UseJitter = options.Retry.UseJitter,
                MaxRetryAttempts = int.MaxValue,
                OnRetry = onRetry,
            })
            .AddCircuitBreaker(new CircuitBreakerStrategyOptions
            {
                ShouldHandle = args => ValueTask.FromResult(IsTransientFailure(classifier, args.Outcome.Exception)),
                FailureRatio = options.CircuitBreaker.FailureRatio,
                MinimumThroughput = options.CircuitBreaker.MinimumThroughput,
                SamplingDuration = options.CircuitBreaker.SamplingDuration,
                BreakDuration = options.CircuitBreaker.BreakDuration,
                StateProvider = stateProvider,
                OnOpened = _ =>
                {
                    onCircuitStateChanged(CircuitState.Open);
                    return default;
                },
                OnClosed = _ =>
                {
                    onCircuitStateChanged(CircuitState.Closed);
                    return default;
                },
                OnHalfOpened = _ =>
                {
                    onCircuitStateChanged(CircuitState.HalfOpen);
                    return default;
                },
            })
            .AddTimeout(options.AttemptTimeout)
            .Build();
    }

    internal static bool ShouldRetry(IWriteErrorClassifier classifier, Exception? error, CancellationToken callerToken)
        => error switch
        {
            null => false,

            OperationCanceledException when callerToken.IsCancellationRequested => false,

            BrokenCircuitException => true,

            OperationCanceledException => true,

            _ => classifier.IsTransient(error),
        };

    private static bool IsTransientFailure(IWriteErrorClassifier classifier, Exception? error)
        => error is not null
           && error is not BrokenCircuitException
           && error is not OperationCanceledException
           && classifier.IsTransient(error);
}
