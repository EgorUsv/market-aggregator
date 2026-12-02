using System.Reflection;
using System.Text;
using MarketAggregator.Core.Abstractions;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace MarketAggregator.Infrastructure.Persistence;

public sealed partial class SchemaInitializer : IDisposable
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
    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile bool _applied;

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

    public bool IsApplied => _applied;

    public void Dispose() => _gate.Dispose();

    public async ValueTask EnsureAppliedAsync(CancellationToken ct)
    {
        if (_applied)
        {
            return;
        }

        await _gate.WaitAsync(ct);
        try
        {
            if (_applied)
            {
                return;
            }

            await ApplyAsync(ct);
            _applied = true;
            LogApplied(_logger, 1);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> TryApplyOnStartupAsync(CancellationToken ct)
    {
        try
        {
            await EnsureAppliedAsync(ct);
            return true;
        }
        catch (Exception failure) when (!ct.IsCancellationRequested && _classifier.IsTransient(failure))
        {
            LogDeferred(_logger, failure);
            return false;
        }
    }

    public async Task InitializeAsync(CancellationToken ct)
    {
        var delay = InitialRetryDelay;

        for (var attempt = 1; ; attempt++)
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                await EnsureAppliedAsync(ct);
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

    [LoggerMessage(Level = LogLevel.Warning, Message = "Database is not reachable at startup: ingestion starts anyway, the schema will be applied before the first write")]
    private static partial void LogDeferred(ILogger logger, Exception failure);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Database schema not applied, attempt {Attempt} hit a transient error, retrying in {DelayMs} ms")]
    private static partial void LogRetry(ILogger logger, int attempt, double delayMs, Exception failure);
}
