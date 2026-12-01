using System.Buffers.Text;
using System.Globalization;
using System.Text;

namespace MarketAggregator.Core.Model;

public readonly record struct TickDeduplicationKey(
    string Source,
    string Ticker,
    DateTimeOffset Timestamp,
    decimal Price,
    decimal Volume)
{
    public const long MicrosecondTicks = 10L;

    private const byte FieldSeparator = (byte)'|';
    private const byte LengthPrefixSeparator = (byte)':';
    private const int DecimalDigitsLimit = 29;

    private const int LengthPrefixMaxBytes = 11;

    public static TickDeduplicationKey From(Tick tick)
        => new(tick.Source, tick.Ticker, TruncateToMicroseconds(tick.Timestamp), tick.Price, tick.Volume);

    public bool Equals(TickDeduplicationKey other)
        => string.Equals(Source, other.Source, StringComparison.Ordinal) &&
           string.Equals(Ticker, other.Ticker, StringComparison.Ordinal) &&
           TruncateToMicroseconds(Timestamp) == TruncateToMicroseconds(other.Timestamp) &&
           Price == other.Price &&
           Volume == other.Volume;

    public override int GetHashCode()
        => HashCode.Combine(
            Source,
            Ticker,
            TruncateToMicroseconds(Timestamp).UtcTicks,
            Price,
            Volume);

    public static DateTimeOffset TruncateToMicroseconds(DateTimeOffset value)
    {
        var utcTicks = value.UtcTicks;
        return new DateTimeOffset(utcTicks - utcTicks % MicrosecondTicks, TimeSpan.Zero);
    }

    public int MaxCanonicalLength
        => 4 * Source.Length + 2 * LengthPrefixMaxBytes
           + 4 * Ticker.Length
           + 24 + 2 * (DecimalDigitsLimit + 8) + 8;

    public bool TryWriteCanonical(Span<byte> destination, out int bytesWritten)
    {
        var writer = new CanonicalWriter(destination);

        if (!writer.TryWriteString(Source) ||
            !writer.TryWriteString(Ticker) ||
            !writer.TryWriteTimestamp(Timestamp) ||
            !writer.TryWriteDecimal(Price) ||
            !writer.TryWriteDecimal(Volume))
        {
            bytesWritten = 0;
            return false;
        }

        bytesWritten = writer.BytesWritten;
        return true;
    }

    private ref struct CanonicalWriter(Span<byte> destination)
    {
        private readonly Span<byte> _destination = destination;
        private int _offset;

        internal readonly int BytesWritten => _offset;

        internal bool TryWriteString(string value)
        {
            var byteLength = Encoding.UTF8.GetByteCount(value);

            if (!Utf8Formatter.TryFormat(byteLength, _destination.Slice(_offset), out var prefixBytes, 'D') ||
                !Advance(prefixBytes) ||
                !TryWrite(LengthPrefixSeparator))
            {
                return false;
            }

            return Encoding.UTF8.TryGetBytes(value, _destination.Slice(_offset), out var written) &&
                   Advance(written) &&
                   TryWrite(FieldSeparator);
        }

        internal bool TryWriteTimestamp(DateTimeOffset timestamp)
            => Utf8Formatter.TryFormat(timestamp.UtcTicks / MicrosecondTicks, _destination.Slice(_offset), out var written, 'D') &&
               Advance(written) && TryWrite(FieldSeparator);

        internal bool TryWriteDecimal(decimal value)
        {
            Span<char> buffer = stackalloc char[DecimalDigitsLimit + 6];
            if (!value.TryFormat(buffer, out var chars, "G29", NumberFormatInfo.InvariantInfo))
            {
                return false;
            }

            var digits = TrimTrailingZeros(buffer[..chars]);
            return Encoding.UTF8.TryGetBytes(digits, _destination.Slice(_offset), out var written) &&
                   Advance(written) && TryWrite(FieldSeparator);
        }

        private bool TryWrite(byte value)
        {
            if (_offset >= _destination.Length)
            {
                return false;
            }

            _destination[_offset++] = value;
            return true;
        }

        private bool Advance(int written)
        {
            if (written > _destination.Length - _offset)
            {
                return false;
            }

            _offset += written;
            return true;
        }

        private static ReadOnlySpan<char> TrimTrailingZeros(ReadOnlySpan<char> digits)
        {
            var dot = digits.IndexOf('.');
            if (dot < 0)
            {
                return digits.IsEmpty ? "0" : digits;
            }

            var last = digits.Length - 1;
            while (last > dot && digits[last] == '0')
            {
                last--;
            }

            var trimmed = last == dot ? digits[..dot] : digits[..(last + 1)];
            return trimmed.IsEmpty ? "0" : trimmed;
        }
    }
}
