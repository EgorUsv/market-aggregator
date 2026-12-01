namespace MarketAggregator.Core.Options;

public sealed class AggregatorOptions
{
    public const string SectionName = "Aggregator";

    public List<SourceOptions> Sources { get; set; } = [];

    public IngestionOptions Ingestion { get; set; } = new();

    public ValidationOptions Validation { get; set; } = new();

    public FormatDriftOptions FormatDrift { get; set; } = new();

    public DeduplicationOptions Deduplication { get; set; } = new();

    public BufferOptions Buffer { get; set; } = new();

    public WriterOptions Writer { get; set; } = new();

    public ShutdownOptions Shutdown { get; set; } = new();

    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();

        if (Sources.Count == 0)
        {
            errors.Add($"{SectionName}: at least one source must be configured.");
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (source, index) in Sources.Select((s, i) => (s, i)))
        {
            var path = $"{SectionName}:Sources[{index}]";
            if (string.IsNullOrWhiteSpace(source.Name))
            {
                errors.Add($"{path}: Name is required.");
            }
            else if (!seen.Add(source.Name))
            {
                errors.Add($"{path}: source name {source.Name} is duplicated.");
            }

            if (string.IsNullOrWhiteSpace(source.Format))
            {
                errors.Add($"{path}: Format is required.");
            }

            if (string.IsNullOrWhiteSpace(source.Url) ||
                !(source.Url.StartsWith("ws://", StringComparison.OrdinalIgnoreCase) ||
                  source.Url.StartsWith("wss://", StringComparison.OrdinalIgnoreCase)))
            {
                errors.Add($"{path}: Url must be ws:// or wss://.");
            }
        }

        errors.AddRange(Ingestion.Validate($"{SectionName}:{nameof(Ingestion)}"));
        errors.AddRange(Validation.Validate($"{SectionName}:{nameof(Validation)}"));
        errors.AddRange(FormatDrift.Validate($"{SectionName}:{nameof(FormatDrift)}"));
        errors.AddRange(Deduplication.Validate($"{SectionName}:{nameof(Deduplication)}"));
        errors.AddRange(Buffer.Validate($"{SectionName}:{nameof(Buffer)}"));
        errors.AddRange(Writer.Validate($"{SectionName}:{nameof(Writer)}"));
        errors.AddRange(Shutdown.Validate($"{SectionName}:{nameof(Shutdown)}"));

        return errors;
    }
}

public sealed class SourceOptions
{
    public string Name { get; set; } = string.Empty;

    public string Format { get; set; } = string.Empty;

    public string Url { get; set; } = string.Empty;
}
