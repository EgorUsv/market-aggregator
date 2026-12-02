using System.Text;
using System.Text.Json.Serialization;

namespace MarketAggregator.Worker.Observability;

public sealed record PulseQueueStatus(string Source, string Status, int Depth, int Capacity)
{
    public int FillPercent => Capacity <= 0 ? 0 : (int)Math.Clamp(Depth * 100L / Capacity, 0, 100);
}

public sealed record PulseReport(
    DateTimeOffset At,
    long Rate,
    IReadOnlyList<PulseQueueStatus> Queues,
    long Written,
    long Duplicates,
    long Dropped,
    long Bad,
    string Database,
    long Reconnects,
    long WriteRetries)
{
    [JsonIgnore]
    public string Line => BuildLine();

    private string BuildLine()
    {
        var builder = new StringBuilder(160);
        builder.Append("[PULSE] Rate: ").Append(Rate).Append(" msg/s | Queues: [");

        for (var i = 0; i < Queues.Count; i++)
        {
            if (i > 0)
            {
                builder.Append(" | ");
            }

            var queue = Queues[i];
            builder.Append(DisplayName(queue.Source));

            if (!string.Equals(queue.Status, "connected", StringComparison.Ordinal))
            {
                builder.Append('(').Append(queue.Status).Append(')');
            }

            builder.Append(": ").Append(queue.FillPercent).Append("% (")
                .Append(queue.Depth).Append('/').Append(queue.Capacity).Append(')');
        }

        builder.Append("] | Written: ").Append(Written)
            .Append(" | Dup: ").Append(Duplicates)
            .Append(" | Drop: ").Append(Dropped)
            .Append(" | Bad: ").Append(Bad)
            .Append(" | DB: ").Append(Database)
            .Append(" | Reconnects: ").Append(Reconnects)
            .Append(" | DB retries: ").Append(WriteRetries);

        return builder.ToString();
    }

    private static string DisplayName(string source)
        => source.Length == 0 ? source : char.ToUpperInvariant(source[0]) + source[1..];
}
