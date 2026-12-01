namespace MarketAggregator.Core.Abstractions;

public interface IWriteErrorClassifier
{
    bool IsTransient(Exception failure);
}
