using System.Text;
using MarketAggregator.Simulator.Generation;

namespace MarketAggregator.Simulator.Formats;

public enum MalformedKind
{
    InvalidSyntax,
    NegativePrice,
    EmptyTicker,
}

public sealed class MalformedMessageFactory
{
    private const int GarbageMinLength = 64;
    private const int GarbageMaxLength = 512;

    private static readonly char[] JunkStarts = ['#', '<', '%', '&', '=', '@', '|'];
    private const string JunkAlphabet = "abcdefjklmnopqrstuvwxyz0123456789{}[]\"\\:/,._-+ ";

    private readonly IQuoteFormatter _formatter;

    public MalformedMessageFactory(IQuoteFormatter formatter) => _formatter = formatter;

    public byte[] Create(PublishedMessage source, MalformedKind kind) => kind switch
    {
        MalformedKind.InvalidSyntax => GarbageBytes(),
        MalformedKind.NegativePrice => _formatter.Serialize(source.Quotes, MessageDefect.NegativePrice),
        MalformedKind.EmptyTicker => _formatter.Serialize(source.Quotes, MessageDefect.EmptyTicker),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "unknown malformed kind"),
    };

    private static byte[] GarbageBytes()
    {
        var length = Random.Shared.Next(GarbageMinLength, GarbageMaxLength);
        var text = new char[length];

        text[0] = JunkStarts[Random.Shared.Next(JunkStarts.Length)];
        for (var i = 1; i < length; i++)
        {
            text[i] = JunkAlphabet[Random.Shared.Next(JunkAlphabet.Length)];
        }

        return Encoding.UTF8.GetBytes(text);
    }
}
