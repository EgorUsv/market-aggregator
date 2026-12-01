using System.Reflection;
using System.Text;
using MarketAggregator.Core.Abstractions;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace MarketAggregator.Infrastructure.Persistence;

public sealed partial class SchemaInitializer
{
    private const string SchemaResourceSuffix = ".Persistence.Schema.sql";

    private const int MaxAttempts = 5;
    private static readonly TimeSpan InitialRetryDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromSeconds(10);

    private static readonly Lazy<string> SchemaSql = new(ReadEmbeddedSchema);

    private readonly NpgsqlDataSource _dataSource;
    private readonly IWriteErrorClassifier _classifier;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<SchemaInitializer> _logger;

    public SchemaInitializer(
        NpgsqlDataSource dataSource,
        IWriteErrorClassifier classifier,
        TimeProvider timeProvider,
        ILogger<SchemaInitializer> logger)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(classifier);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);

        _dataSource = dataSource;
        _classifier = classifier;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task InitializeAsync(CancellationToken ct)
    {
        var delay = InitialRetryDelay;

        for (var attempt = 1; ; attempt++)
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                await ApplyAsync(ct);
                LogApplied(_logger, attempt);
                return;
            }
            catch (Exception failure) when (attempt < MaxAttempts && !ct.IsCancellationRequested && _classifier.IsTransient(failure))
            {
                LogRetry(_logger, attempt, delay.TotalMilliseconds, failure);
                await Task.Delay(delay, _timeProvider, ct);
                delay = TimeSpan.FromMilliseconds(Math.Min(delay.TotalMilliseconds * 2, MaxRetryDelay.TotalMilliseconds));
            }
        }
    }

    private async Task ApplyAsync(CancellationToken ct)
    {
        await using var command = _dataSource.CreateCommand(SchemaSql.Value);
        await command.ExecuteNonQueryAsync(ct);
    }

    private static string ReadEmbeddedSchema()
    {
        var assembly = typeof(SchemaInitializer).Assembly;
        var resourceName = assembly.GetManifestResourceNames()
            .SingleOrDefault(static name => name.EndsWith(SchemaResourceSuffix, StringComparison.Ordinal));

        if (resourceName is null)
        {
            throw new InvalidOperationException(
                $"Embedded resource '{SchemaResourceSuffix}' was not found in assembly {assembly.FullName}: " +
                "Persistence/Schema.sql must be marked as EmbeddedResource in the csproj.");
        }

        using var stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Failed to open embedded resource '{resourceName}'.");

        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Database schema applied (attempts: {Attempts})")]
    private static partial void LogApplied(ILogger logger, int attempts);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Database schema not applied, attempt {Attempt} hit a transient error, retrying in {DelayMs} ms")]
    private static partial void LogRetry(ILogger logger, int attempt, double delayMs, Exception failure);
}
