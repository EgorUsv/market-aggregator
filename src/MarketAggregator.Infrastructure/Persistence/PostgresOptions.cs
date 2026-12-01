using Npgsql;

namespace MarketAggregator.Infrastructure.Persistence;

public sealed class PostgresOptions
{
    private static readonly TimeSpan DefaultIdleLifetime = TimeSpan.FromMinutes(5);

    public string ConnectionString { get; set; } = string.Empty;

    public string TableName { get; set; } = "ticks";

    public TimeSpan CommandTimeout { get; set; } = TimeSpan.FromSeconds(10);

    public bool Pooling { get; set; } = true;

    public int MinPoolSize { get; set; } = 2;

    public int MaxPoolSize { get; set; } = 8;

    public TimeSpan ConnectionIdleLifetime { get; set; } = DefaultIdleLifetime;

    public IReadOnlyList<string> Validate(string path)
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(ConnectionString))
        {
            errors.Add($"{path}.{nameof(ConnectionString)} is required.");
        }
        else
        {
            try
            {
                _ = new NpgsqlConnectionStringBuilder(ConnectionString);
            }
            catch (Exception error) when (error is ArgumentException or FormatException or NotSupportedException or KeyNotFoundException or InvalidCastException)
            {
                errors.Add($"{path}.{nameof(ConnectionString)} cannot be parsed: {error.Message}");
            }
        }

        if (CommandTimeout < TimeSpan.FromSeconds(1))
        {
            errors.Add($"{path}.{nameof(CommandTimeout)} must be at least 1 second: Npgsql accepts whole seconds.");
        }

        if (string.IsNullOrWhiteSpace(TableName))
        {
            errors.Add($"{path}.{nameof(TableName)} is required.");
        }
        else if (!IsSafeIdentifier(TableName))
        {
            errors.Add($"{path}.{nameof(TableName)}: only ASCII letters, digits and '_' are allowed, the first character must not be a digit, up to 63 characters (got '{TableName}').");
        }

        if (MaxPoolSize < 1)
        {
            errors.Add($"{path}.{nameof(MaxPoolSize)} must be at least 1.");
        }

        if (MinPoolSize < 0)
        {
            errors.Add($"{path}.{nameof(MinPoolSize)} must not be negative.");
        }

        if (MinPoolSize > MaxPoolSize)
        {
            errors.Add($"{path}.{nameof(MinPoolSize)} ({MinPoolSize}) must not exceed {nameof(MaxPoolSize)} ({MaxPoolSize}).");
        }

        if (!Pooling && MinPoolSize > 0)
        {
            errors.Add($"{path}: {nameof(MinPoolSize)} is set while {nameof(Pooling)} = false.");
        }

        if (ConnectionIdleLifetime < TimeSpan.Zero)
        {
            errors.Add($"{path}.{nameof(ConnectionIdleLifetime)} must not be negative.");
        }

        return errors;
    }

    public NpgsqlDataSource BuildDataSource()
    {
        var settings = new NpgsqlConnectionStringBuilder(ConnectionString)
        {
            Pooling = Pooling,
            MinPoolSize = MinPoolSize,
            MaxPoolSize = MaxPoolSize,
            CommandTimeout = Seconds(CommandTimeout),
        };

        if (ConnectionIdleLifetime > TimeSpan.Zero)
        {
            settings.ConnectionIdleLifetime = Seconds(ConnectionIdleLifetime);
        }

        return new NpgsqlDataSourceBuilder(settings.ConnectionString).Build();
    }

    private static int Seconds(TimeSpan value) => (int)Math.Round(value.TotalSeconds, MidpointRounding.AwayFromZero);

    private static bool IsSafeIdentifier(string name)
    {
        if (name.Length is 0 or > 63 || !char.IsAsciiLetter(name[0]) && name[0] != '_')
        {
            return false;
        }

        for (var i = 1; i < name.Length; i++)
        {
            if (!char.IsAsciiLetterOrDigit(name[i]) && name[i] != '_')
            {
                return false;
            }
        }

        return true;
    }
}
