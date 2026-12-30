using System.Text.Json;
using ExchangeRateLite.Library.Helpers;
using ExchangeRateLite.Library.Models;
using SQLite;

namespace ExchangeRateLite.Library.Services;

public sealed class UserDataMigrationService : IUserDataMigrationService
{
    private const string DatabaseFileName = "exchange-rate-lite.db3";
    private const string PreferencesFileName = "preferences.json";
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly ILocalDatabase _database;
    private readonly IAppPathProvider _paths;
    private readonly IPreferenceStorage _preferences;
    private readonly IDateTimeProvider _clock;
    private readonly IAppLogger? _logger;

    public UserDataMigrationService(
        ILocalDatabase database,
        IAppPathProvider paths,
        IPreferenceStorage preferences,
        IDateTimeProvider clock,
        IAppLogger? logger = null)
    {
        _database = database;
        _paths = paths;
        _preferences = preferences;
        _clock = clock;
        _logger = logger;
    }

    public async Task<MigrationReport> MigrateAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _database.InitializeAsync();
        var connection = await _database.GetConnectionAsync();
        var report = new MigrationReport();
        var currentDatabasePath = Path.GetFullPath(
            _paths.GetLocalFilePath(DatabaseFileName));
        var currentPreferencesPath = Path.GetFullPath(
            _paths.GetLocalFilePath(PreferencesFileName));

        foreach (var sourcePath in _paths
                     .GetLegacyLocalFilePaths(DatabaseFileName)
                     .Select(Path.GetFullPath)
                     .Where(p => !PathsEqual(p, currentDatabasePath))
                     .Distinct(PathComparer))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!File.Exists(sourcePath))
            {
                continue;
            }

            var markerKey = CreateMarkerKey("database", sourcePath);
            if (await HasCompletedMigrationAsync(connection, markerKey))
            {
                continue;
            }

            try
            {
                await MergeDatabaseAsync(
                    connection,
                    sourcePath,
                    markerKey,
                    cancellationToken);
            }
            catch (Exception ex)
            {
                var warning =
                    $"旧数据库迁移失败：{sourcePath}。请关闭可能占用该文件的程序后重试。";
                report.AddWarning(warning);
                if (_logger is not null)
                {
                    await _logger.ErrorAsync(
                        "UserDataMigrationService.MigrateDatabase",
                        ex);
                }
            }
        }

        foreach (var sourcePath in _paths
                     .GetLegacyLocalFilePaths(PreferencesFileName)
                     .Select(Path.GetFullPath)
                     .Where(p => !PathsEqual(p, currentPreferencesPath))
                     .Distinct(PathComparer))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!File.Exists(sourcePath))
            {
                continue;
            }

            var markerKey = CreateMarkerKey("preferences", sourcePath);
            if (await HasCompletedMigrationAsync(connection, markerKey))
            {
                continue;
            }

            try
            {
                if (!File.Exists(currentPreferencesPath))
                {
                    var json = await File.ReadAllTextAsync(
                        sourcePath,
                        cancellationToken);
                    var preferences =
                        JsonSerializer.Deserialize<AppPreferences>(
                            json,
                            SerializerOptions)
                        ?? new AppPreferences();
                    await _preferences.SavePreferencesAsync(
                        preferences,
                        cancellationToken);
                }

                await MarkCompletedAsync(
                    connection,
                    markerKey,
                    cancellationToken);
            }
            catch (Exception ex)
            {
                report.AddWarning(
                    $"旧设置迁移失败：{sourcePath}。将暂时使用默认设置。");
                if (_logger is not null)
                {
                    await _logger.ErrorAsync(
                        "UserDataMigrationService.MigratePreferences",
                        ex);
                }
            }
        }

        return report;
    }

    private async Task MergeDatabaseAsync(
        SQLiteAsyncConnection destination,
        string sourcePath,
        string markerKey,
        CancellationToken cancellationToken)
    {
        var source = new SQLiteAsyncConnection(
            sourcePath,
            SQLiteOpenFlags.ReadOnly | SQLiteOpenFlags.FullMutex);
        try
        {
            var history = await ReadIfTableExistsAsync<ConversionRecord>(
                source,
                "conversion_history");
            cancellationToken.ThrowIfCancellationRequested();
            var pairs = await ReadIfTableExistsAsync<SavedCurrencyPair>(
                source,
                "saved_currency_pair");
            cancellationToken.ThrowIfCancellationRequested();
            var cartItems = await ReadIfTableExistsAsync<CurrencyCartItem>(
                source,
                "currency_cart_item");
            cancellationToken.ThrowIfCancellationRequested();
            var caches = await ReadIfTableExistsAsync<RateCacheRecord>(
                source,
                "rate_cache");
            cancellationToken.ThrowIfCancellationRequested();
            var metadata = await ReadIfTableExistsAsync<CurrencyMetadata>(
                source,
                "currency_metadata");
            cancellationToken.ThrowIfCancellationRequested();

            await destination.RunInTransactionAsync(transaction =>
            {
                MergeHistory(transaction, history);
                MergeSavedPairs(transaction, pairs);
                MergeCartItems(transaction, cartItems);
                MergeRateCache(transaction, caches);
                MergeCurrencyMetadata(transaction, metadata);
                transaction.Insert(new LegacyMigrationStateRecord
                {
                    SourceKey = markerKey,
                    CompletedAt = _clock.Now
                });
            });
        }
        finally
        {
            await source.CloseAsync();
        }
    }

    private static async Task<List<T>> ReadIfTableExistsAsync<T>(
        SQLiteAsyncConnection source,
        string tableName)
        where T : new()
    {
        if (!await TableExistsAsync(source, tableName))
        {
            return [];
        }

        return await source.Table<T>().ToListAsync();
    }

    private static void MergeHistory(
        SQLiteConnection transaction,
        IReadOnlyList<ConversionRecord> legacyRecords)
    {
        if (legacyRecords.Count == 0)
        {
            return;
        }

        var existingKeys = transaction.Table<ConversionRecord>()
            .ToList()
            .Select(CreateHistoryKey)
            .ToHashSet();
        foreach (var legacyRecord in legacyRecords
                     .OrderBy(p => p.CreatedAt)
                     .ThenBy(p => p.Id))
        {
            if (!existingKeys.Add(CreateHistoryKey(legacyRecord)))
            {
                continue;
            }

            legacyRecord.Id = 0;
            transaction.Insert(legacyRecord);
        }

        var allRecords = transaction.Table<ConversionRecord>()
            .OrderByDescending(p => p.CreatedAt)
            .ThenByDescending(p => p.Id)
            .ToList();
        foreach (var oldRecord in allRecords.Skip(AppConstants.HistoryLimit))
        {
            transaction.Delete<ConversionRecord>(oldRecord.Id);
        }
    }

    private static void MergeSavedPairs(
        SQLiteConnection transaction,
        IReadOnlyList<SavedCurrencyPair> legacyPairs)
    {
        if (legacyPairs.Count == 0)
        {
            return;
        }

        var existingPairs = transaction.Table<SavedCurrencyPair>().ToList();
        var existingKeys = existingPairs
            .Select(p => (p.BaseCurrency, p.QuoteCurrency))
            .ToHashSet();
        var nextSortOrder = existingPairs
            .Select(p => p.SortOrder)
            .DefaultIfEmpty(0)
            .Max();
        foreach (var legacyPair in legacyPairs
                     .OrderBy(p => p.SortOrder)
                     .ThenBy(p => p.Id))
        {
            var key = (legacyPair.BaseCurrency, legacyPair.QuoteCurrency);
            if (!existingKeys.Add(key))
            {
                continue;
            }

            legacyPair.Id = 0;
            legacyPair.SortOrder = ++nextSortOrder;
            transaction.Insert(legacyPair);
        }
    }

    private static void MergeCartItems(
        SQLiteConnection transaction,
        IReadOnlyList<CurrencyCartItem> legacyItems)
    {
        if (legacyItems.Count == 0)
        {
            return;
        }

        var existingItems = transaction.Table<CurrencyCartItem>().ToList();
        var existingKeys = existingItems
            .Select(CreateCartItemKey)
            .ToHashSet();
        var nextSortOrder = existingItems
            .Select(p => p.SortOrder)
            .DefaultIfEmpty(0)
            .Max();
        foreach (var legacyItem in legacyItems
                     .OrderBy(p => p.SortOrder)
                     .ThenBy(p => p.Id))
        {
            if (!existingKeys.Add(CreateCartItemKey(legacyItem)))
            {
                continue;
            }

            legacyItem.Id = 0;
            legacyItem.SortOrder = ++nextSortOrder;
            transaction.Insert(legacyItem);
        }
    }

    private static void MergeRateCache(
        SQLiteConnection transaction,
        IReadOnlyList<RateCacheRecord> legacyRecords)
    {
        if (legacyRecords.Count == 0)
        {
            return;
        }

        var existingKeys = transaction.Table<RateCacheRecord>()
            .ToList()
            .Select(p => p.CacheKey)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var legacyRecord in legacyRecords)
        {
            if (existingKeys.Add(legacyRecord.CacheKey))
            {
                transaction.Insert(legacyRecord);
            }
        }
    }

    private static void MergeCurrencyMetadata(
        SQLiteConnection transaction,
        IReadOnlyList<CurrencyMetadata> legacyMetadata)
    {
        if (legacyMetadata.Count == 0)
        {
            return;
        }

        var existingCodes = transaction.Table<CurrencyMetadata>()
            .ToList()
            .Select(p => p.Code)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var legacyItem in legacyMetadata)
        {
            if (existingCodes.Add(legacyItem.Code))
            {
                transaction.Insert(legacyItem);
            }
        }
    }

    private async Task<bool> HasCompletedMigrationAsync(
        SQLiteAsyncConnection connection,
        string markerKey) =>
        await connection.Table<LegacyMigrationStateRecord>()
            .FirstOrDefaultAsync(p => p.SourceKey == markerKey) is not null;

    private async Task MarkCompletedAsync(
        SQLiteAsyncConnection connection,
        string markerKey,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await connection.InsertOrReplaceAsync(
            new LegacyMigrationStateRecord
            {
                SourceKey = markerKey,
                CompletedAt = _clock.Now
            });
    }

    private static async Task<bool> TableExistsAsync(
        SQLiteAsyncConnection connection,
        string tableName) =>
        await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM sqlite_master " +
            "WHERE type = 'table' AND name = ?",
            tableName) > 0;

    private static string CreateMarkerKey(string kind, string sourcePath) =>
        $"{kind}:{NormalizePath(sourcePath)}";

    private static string NormalizePath(string path) =>
        OperatingSystem.IsWindows()
            ? Path.GetFullPath(path).ToUpperInvariant()
            : Path.GetFullPath(path);

    private static StringComparer PathComparer =>
        OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase
            : StringComparer.Ordinal;

    private static bool PathsEqual(string first, string second) =>
        string.Equals(
            Path.GetFullPath(first),
            Path.GetFullPath(second),
            OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal);

    private static HistoryRecordKey CreateHistoryKey(
        ConversionRecord record) =>
        new(
            record.BaseCurrency,
            record.QuoteCurrency,
            record.Amount,
            record.Rate,
            record.Result,
            record.CreatedAt.Ticks);

    private static CartItemKey CreateCartItemKey(
        CurrencyCartItem item) =>
        new(
            item.Label,
            item.CurrencyCode,
            item.UnitPrice,
            item.Quantity,
            item.CreatedAt.Ticks);

    private readonly record struct HistoryRecordKey(
        string BaseCurrency,
        string QuoteCurrency,
        decimal Amount,
        decimal Rate,
        decimal Result,
        long CreatedAtTicks);

    private readonly record struct CartItemKey(
        string Label,
        string CurrencyCode,
        decimal UnitPrice,
        decimal Quantity,
        long CreatedAtTicks);
}
