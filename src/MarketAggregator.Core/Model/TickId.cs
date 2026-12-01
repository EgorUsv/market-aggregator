using System.Buffers;
using System.IO.Hashing;

namespace MarketAggregator.Core.Model;

public readonly record struct TickId(Guid Value)
{
    public static readonly TickId Empty = new(Guid.Empty);

    private const int StackBufferBytes = 512;

    public bool IsEmpty => Value == Guid.Empty;

    public override string ToString() => Value.ToString("D");

    public static TickId Compute(in TickDeduplicationKey key)
    {
        Span<byte> buffer = stackalloc byte[StackBufferBytes];
        if (key.TryWriteCanonical(buffer, out var written))
        {
            return new TickId(Hash(buffer[..written]));
        }

        var rented = ArrayPool<byte>.Shared.Rent(key.MaxCanonicalLength);
        try
        {
            if (!key.TryWriteCanonical(rented, out written))
            {
                throw new InvalidOperationException($"Canonical key form did not fit into {rented.Length} bytes.");
            }

            return new TickId(Hash(rented.AsSpan(0, written)));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    private static Guid Hash(ReadOnlySpan<byte> canonical)
    {
        Span<byte> hash = stackalloc byte[16];
        XxHash128.Hash(canonical, hash);
        return new Guid(hash);
    }
}
