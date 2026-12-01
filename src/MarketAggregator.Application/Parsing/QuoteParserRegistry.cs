using System.Text;
using MarketAggregator.Core.Abstractions;

namespace MarketAggregator.Application.Parsing;

public sealed class QuoteParserRegistry : IQuoteParserRegistry
{
    private readonly Dictionary<string, IQuoteParser> _byFormat = new(StringComparer.OrdinalIgnoreCase);

    public QuoteParserRegistry(IEnumerable<IQuoteParser> parsers)
    {
        foreach (var parser in parsers)
        {
            if (!_byFormat.TryAdd(parser.Format, parser))
            {
                throw new InvalidOperationException($"Format {parser.Format} registered twice: {parser.GetType().Name}.");
            }
        }
    }

    public IReadOnlyCollection<string> Formats => _byFormat.Keys;

    public bool TryGet(string format, out IQuoteParser parser)
        => _byFormat.TryGetValue(format, out parser!);

    public IQuoteParser Resolve(string format)
    {
        if (_byFormat.TryGetValue(format, out var parser))
        {
            return parser;
        }

        var known = new StringBuilder();
        foreach (var key in _byFormat.Keys.OrderBy(static k => k, StringComparer.Ordinal))
        {
            if (known.Length > 0)
            {
                known.Append(", ");
            }

            known.Append(key);
        }

        throw new InvalidOperationException($"Unknown source format '{format}'. Known formats: {known}.");
    }
}
