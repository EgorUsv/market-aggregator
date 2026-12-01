using MarketAggregator.Core.Model;

namespace MarketAggregator.Core.Abstractions;

public interface ISourceStatusRegistry
{
    void Update(SourceDescriptor source, SourceState state, string? detail = null);

    IReadOnlyList<SourceStatus> Snapshot();
}
