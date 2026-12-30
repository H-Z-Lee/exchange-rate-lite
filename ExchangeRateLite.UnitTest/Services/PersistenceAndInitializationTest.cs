using System.Globalization;
using ExchangeRateLite.Library.DTOs;
using ExchangeRateLite.Library.Helpers;
using ExchangeRateLite.Library.Models;
using ExchangeRateLite.Library.Services;
using Moq;
using SQLite;

namespace ExchangeRateLite.UnitTest.Services;

public class PersistenceAndInitializationTest
{
    [Fact]
    public async Task DatabaseMigration_RemovesDuplicateIndexes()
    {
        var directory = CreateTempDirectory();
        var database = new LocalDatabase(new FixedPathProvider(directory));
        var connection = await database.GetConnectionAsync();

        try
        {
            await connection.CreateTableAsync<ConversionRecord>();
            await connection.CreateTableAsync<SavedCurrencyPair>();
            await connection.CreateTableAsync<CurrencyCartItem>();
            await connection.ExecuteAsync(
                "CREATE INDEX ix_conversion_history_created_at " +
                "ON conversion_history(CreatedAt)");
            await connection.ExecuteAsync(
                "CREATE INDEX ix_saved_pair_sort_order " +
                "ON saved_currency_pair(SortOrder)");
            await connection.ExecuteAsync(
                "CREATE INDEX ix_cart_item_sort_order " +
                "ON currency_cart_item(SortOrder)");
            await connection.ExecuteAsync("PRAGMA user_version = 1");
            await database.InitializeAsync();
            var indexes = await connection.QueryAsync<IndexRecord>(
                "SELECT name FROM sqlite_master WHERE type='index'");
            var names = indexes.Select(p => p.Name).ToList();

            Assert.Equal(
                3,
                await connection.ExecuteScalarAsync<int>("PRAGMA user_version"));
            Assert.Contains("conversion_history_CreatedAt", names);
            Assert.Contains("saved_currency_pair_SortOrder", names);
            Assert.Contains("currency_cart_item_SortOrder", names);
            Assert.DoesNotContain("ix_conversion_history_created_at", names);
            Assert.DoesNotContain("ix_saved_pair_sort_order", names);
            Assert.DoesNotContain("ix_cart_item_sort_order", names);
        }
        finally
        {
            await connection.CloseAsync();
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task DecimalStorage_UpgradesNumericColumnsAndRoundTripsExactValues()
    {
        var directory = CreateTempDirectory();
        var provider = new FixedPathProvider(directory);
        var database = new LocalDatabase(provider);
        var connection = await database.GetConnectionAsync();
        var originalCulture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
        const decimal price = 12.34567890123456789m;
        const decimal quantity = 9007199254740993m;
        const decimal rate = 0.0000000000000000000000000001m;
        const decimal result = 0.1234567890123456789012345678m;

        try
        {
            await CreateNumericTablesAsync(connection);
            var timestamp = new DateTime(2026, 11, 27, 13, 0, 0);
            await connection.ExecuteAsync(
                "INSERT INTO conversion_history VALUES (41, 'CNY', 'USD', 100.25, 0.14, 14.035, ?)",
                timestamp.Ticks);
            await connection.ExecuteAsync(
                "INSERT INTO currency_cart_item VALUES (53, 'Existing', 'USD', 3.125, 2, 4, ?)",
                timestamp.Ticks);
            await connection.ExecuteAsync("PRAGMA user_version = 2");

            var history = new ConversionHistoryStorage(database);
            var cart = new CurrencyCartService(database, new DateTimeProvider());
            var previousRecord = Assert.Single(await history.GetRecentAsync());
            Assert.Equal((41, 100.25m, 0.14m, 14.035m, timestamp),
                (previousRecord.Id, previousRecord.Amount, previousRecord.Rate, previousRecord.Result, previousRecord.CreatedAt));
            var oldItem = Assert.Single(await cart.GetItemsAsync());
            Assert.Equal((53, 3.125m, 2m, 4, timestamp),
                (oldItem.Id, oldItem.UnitPrice, oldItem.Quantity, oldItem.SortOrder, oldItem.CreatedAt));

            oldItem.UnitPrice = price;
            oldItem.Quantity = quantity;
            Assert.True(await cart.SaveItemAsync(oldItem));
            var record = new ConversionRecord
            {
                BaseCurrency = "CNY", QuoteCurrency = "EUR",
                Amount = price, Rate = rate, Result = result, CreatedAt = timestamp.AddMinutes(1)
            };
            await history.AddAsync(record);
            await connection.CloseAsync();

            var reopened = new LocalDatabase(provider);
            connection = await reopened.GetConnectionAsync();
            var restoredCart = Assert.Single(await new CurrencyCartService(reopened, new DateTimeProvider()).GetItemsAsync());
            var restoredHistory = await new ConversionHistoryStorage(reopened).GetRecentAsync();
            Assert.Equal((53, price, quantity), (restoredCart.Id, restoredCart.UnitPrice, restoredCart.Quantity));
            Assert.Collection(restoredHistory,
                saved => Assert.Equal((record.Id, price, rate, result),
                    (saved.Id, saved.Amount, saved.Rate, saved.Result)),
                saved => Assert.Equal(previousRecord.Id, saved.Id));
            Assert.Equal("12.34567890123456789", await connection.ExecuteScalarAsync<string>(
                "SELECT UnitPrice FROM currency_cart_item WHERE Id = 53"));
            Assert.Equal("text", await connection.ExecuteScalarAsync<string>(
                "SELECT typeof(UnitPrice) FROM currency_cart_item WHERE Id = 53"));
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
            await connection.CloseAsync();
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task CacheCleanup_DeletesOnlyRecordsPastRetention()
    {
        var directory = CreateTempDirectory();
        var database = new LocalDatabase(new FixedPathProvider(directory));
        var connection = await database.GetConnectionAsync();
        var cache = new RateCacheStorage(database);
        var now = new DateTime(2026, 12, 3, 12, 0, 0);

        try
        {
            await cache.SaveAsync(new RateCacheRecord
            {
                CacheKey = "expired",
                Payload = "{}",
                ExpiresAt = now.Subtract(AppConstants.CacheRetention).AddMinutes(-1)
            });
            await cache.SaveAsync(new RateCacheRecord
            {
                CacheKey = "active",
                Payload = "{}",
                ExpiresAt = now.AddDays(-1)
            });

            var removed = await cache.DeleteExpiredBeforeAsync(
                now.Subtract(AppConstants.CacheRetention));

            Assert.Equal(1, removed);
            Assert.Null(await cache.GetAsync("expired"));
            Assert.NotNull(await cache.GetAsync("active"));
        }
        finally
        {
            await connection.CloseAsync();
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task RateRange_OfflineAfterDateChanges_ReusesOnlyOverlappingObservations()
    {
        var directory = CreateTempDirectory();
        var database = new LocalDatabase(new FixedPathProvider(directory));
        var connection = await database.GetConnectionAsync();
        var cache = new RateCacheStorage(database);
        var oldStart = new DateOnly(2026, 12, 1);
        var oldEnd = new DateOnly(2026, 12, 7);
        var newStart = oldStart.AddDays(1);
        var newEnd = oldEnd.AddDays(1);
        var now = oldEnd.ToDateTime(new TimeOnly(12, 0));
        var clock = new Mock<IDateTimeProvider>();
        clock.SetupGet(p => p.Now).Returns(() => now);
        var client = new Mock<IFinancialDataClient>(MockBehavior.Strict);
        client.Setup(p => p.GetRangeAsync("CNY", oldStart, oldEnd,
                It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RangeRatesResponse
            {
                Base = "CNY",
                Items =
                [
                    new() { Date = "2026-12-01", Quote = "USD", Rate = 0.13m },
                    new() { Date = "2026-12-02", Quote = "USD", Rate = 0.14m },
                    new() { Date = "2026-12-07", Quote = "USD", Rate = 0.15m }
                ]
            });
        client.Setup(p => p.GetRangeAsync("CNY", newStart, newEnd,
                It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("offline"));
        var service = new ExchangeRateService(client.Object, cache, clock.Object);

        try
        {
            var online = await service.GetRangeAsync("CNY", oldStart, oldEnd,
                quoteCurrencies: ["USD"]);
            Assert.False(online.IsFromCache);
            Assert.Equal(3, online.Items.Count);
            now = now.AddDays(1);

            var offline = await service.GetRangeAsync("CNY", newStart, newEnd,
                quoteCurrencies: ["usd"]);

            Assert.True(offline.IsFromCache);
            Assert.True(offline.IsStale);
            Assert.True(offline.RefreshFailed);
            Assert.Equal("offline", offline.FallbackReason);
            Assert.Equal(newStart, offline.StartDate);
            Assert.Equal(newEnd, offline.EndDate);
            Assert.Equal(online.FetchedAt, offline.FetchedAt);
            Assert.Equal(new[] { newStart, oldEnd }, offline.Items.Select(p => p.Date));
            Assert.Equal(new[] { 0.14m, 0.15m }, offline.Items.Select(p => p.Rates["USD"]));
            Assert.Null(await cache.GetAsync("range:v2:CNY:USD:20261202:20261208"));

            await Assert.ThrowsAsync<HttpRequestException>(() =>
                service.GetRangeAsync("CNY", newStart, newEnd, quoteCurrencies: ["EUR"]));
            client.Verify(p => p.GetRangeAsync("CNY", newStart, newEnd,
                It.Is<IReadOnlyCollection<string>>(quotes => quotes.SequenceEqual(new[] { "USD" })),
                It.IsAny<CancellationToken>()), Times.Once);
        }
        finally
        {
            await connection.CloseAsync();
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task CartUpdate_ForMissingRow_ReturnsFalse()
    {
        var directory = CreateTempDirectory();
        var database = new LocalDatabase(new FixedPathProvider(directory));
        var connection = await database.GetConnectionAsync();
        var clock = new Mock<IDateTimeProvider>();
        clock.SetupGet(p => p.Now).Returns(new DateTime(2026, 12, 3));
        var service = new CurrencyCartService(database, clock.Object);

        try
        {
            await database.InitializeAsync();
            var saved = await service.SaveItemAsync(new CurrencyCartItem
            {
                Id = 999,
                CurrencyCode = "USD",
                UnitPrice = 10m,
                Quantity = 1m
            });

            Assert.False(saved);
        }
        finally
        {
            await connection.CloseAsync();
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task SavedPairStorage_DeduplicatesPairs()
    {
        var directory = CreateTempDirectory();
        var database = new LocalDatabase(new FixedPathProvider(directory));
        var connection = await database.GetConnectionAsync();
        var clock = new Mock<IDateTimeProvider>();
        clock.SetupGet(p => p.Now).Returns(new DateTime(2026, 12, 3));
        var storage = new SavedPairStorage(database, clock.Object);
        var pair = new CurrencyPair("CNY", "USD");

        try
        {
            Assert.True(await storage.AddAsync(pair));
            Assert.False(await storage.AddAsync(pair));
            Assert.Single(await storage.GetAllAsync());
        }
        finally
        {
            await connection.CloseAsync();
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task ConversionHistoryStorage_EnforcesTwoHundredRecordLimit()
    {
        var directory = CreateTempDirectory();
        var database = new LocalDatabase(new FixedPathProvider(directory));
        var connection = await database.GetConnectionAsync();
        var storage = new ConversionHistoryStorage(database);
        var now = new DateTime(2026, 12, 3, 12, 0, 0);

        try
        {
            await database.InitializeAsync();
            await connection.InsertAllAsync(
                Enumerable.Range(1, 200).Select(index => new ConversionRecord
                {
                    BaseCurrency = "CNY",
                    QuoteCurrency = "USD",
                    Amount = index,
                    Rate = 0.15m,
                    Result = index * 0.15m,
                    CreatedAt = now.AddSeconds(index)
                }));
            await storage.AddAsync(new ConversionRecord
            {
                BaseCurrency = "CNY",
                QuoteCurrency = "USD",
                Amount = 201,
                Rate = 0.15m,
                Result = 30.15m,
                CreatedAt = now.AddHours(1)
            });

            var records = await storage.GetRecentAsync();

            Assert.Equal(200, records.Count);
            Assert.Equal(201m, records[0].Amount);
        }
        finally
        {
            await connection.CloseAsync();
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task Initialization_MigratesLegacyDataOnceAndPreservesDeletion()
    {
        var directory = CreateTempDirectory();
        var targetDirectory = Path.Combine(directory, "current");
        var legacyDirectory = Path.Combine(directory, "legacy");
        Directory.CreateDirectory(targetDirectory);
        Directory.CreateDirectory(legacyDirectory);
        var legacyPath = Path.Combine(
            legacyDirectory,
            "exchange-rate-lite.db3");
        var legacyConnection = new SQLiteAsyncConnection(
            legacyPath,
            SQLiteOpenFlags.ReadWrite |
            SQLiteOpenFlags.Create |
            SQLiteOpenFlags.FullMutex);
        SQLiteAsyncConnection? currentConnection = null;
        var createdAt = new DateTime(2026, 12, 3, 12, 0, 0);
        var clock = new Mock<IDateTimeProvider>();
        clock.SetupGet(p => p.Now).Returns(createdAt);
        clock.SetupGet(p => p.Today)
            .Returns(DateOnly.FromDateTime(createdAt));

        try
        {
            await legacyConnection.CreateTableAsync<ConversionRecord>();
            await legacyConnection.CreateTableAsync<SavedCurrencyPair>();
            await legacyConnection.CreateTableAsync<CurrencyCartItem>();
            await legacyConnection.CreateTableAsync<RateCacheRecord>();
            await legacyConnection.CreateTableAsync<CurrencyMetadata>();
            await legacyConnection.InsertAsync(new ConversionRecord
            {
                BaseCurrency = "CNY",
                QuoteCurrency = "JPY",
                Amount = 100m,
                Rate = 24.16m,
                Result = 2416m,
                CreatedAt = createdAt
            });
            await legacyConnection.InsertAsync(new SavedCurrencyPair
            {
                BaseCurrency = "CNY",
                QuoteCurrency = "USD",
                SortOrder = 1,
                CreatedAt = createdAt
            });
            await legacyConnection.InsertAsync(new CurrencyCartItem
            {
                Label = "咖啡",
                CurrencyCode = "USD",
                UnitPrice = 3.5m,
                Quantity = 2m,
                SortOrder = 1,
                CreatedAt = createdAt
            });
            await legacyConnection.InsertAsync(new RateCacheRecord
            {
                CacheKey = "latest:v2:CNY",
                Payload = "{}",
                DataDate = createdAt.Date,
                FetchedAt = createdAt,
                ExpiresAt = createdAt.AddHours(6)
            });
            await legacyConnection.InsertAsync(new CurrencyMetadata
            {
                Code = "CNY",
                DisplayName = "人民币",
                EnglishName = "Chinese Yuan",
                Symbol = "¥",
                DecimalDigits = 2
            });
            await legacyConnection.CloseAsync();
            await File.WriteAllTextAsync(
                Path.Combine(legacyDirectory, "preferences.json"),
                """
                {
                  "DefaultBaseCurrency": "EUR",
                  "DefaultQuoteCurrency": "JPY",
                  "DecimalPlaces": 4,
                  "CachePolicy": "cache-first"
                }
                """);

            var provider = new FixedPathProvider(
                targetDirectory,
                legacyDirectory);
            var database = new LocalDatabase(provider);
            await database.InitializeAsync();
            var migration = new UserDataMigrationService(
                database,
                provider,
                new FilePreferenceStorage(provider),
                clock.Object);
            var report = await migration.MigrateAsync();
            currentConnection = await database.GetConnectionAsync();

            Assert.False(report.HasWarnings);
            Assert.Single(
                await currentConnection.Table<ConversionRecord>().ToListAsync());
            Assert.Single(
                await currentConnection.Table<SavedCurrencyPair>().ToListAsync());
            Assert.Single(
                await currentConnection.Table<CurrencyCartItem>().ToListAsync());
            Assert.Single(
                await currentConnection.Table<RateCacheRecord>().ToListAsync());
            Assert.Single(
                await currentConnection.Table<CurrencyMetadata>().ToListAsync());
            var preferences = await new FilePreferenceStorage(provider)
                .GetPreferencesAsync();
            Assert.Equal("EUR", preferences.DefaultBaseCurrency);
            Assert.Equal("JPY", preferences.DefaultQuoteCurrency);
            Assert.Equal(4, preferences.DecimalPlaces);

            await migration.MigrateAsync();
            Assert.Single(
                await currentConnection.Table<ConversionRecord>().ToListAsync());
            await currentConnection.DeleteAllAsync<ConversionRecord>();
            await currentConnection.DeleteAllAsync<SavedCurrencyPair>();
            await currentConnection.DeleteAllAsync<CurrencyCartItem>();
            await currentConnection.CloseAsync();
            currentConnection = null;

            var reopened = new LocalDatabase(provider);
            await reopened.InitializeAsync();
            var reopenedMigration = new UserDataMigrationService(
                reopened,
                provider,
                new FilePreferenceStorage(provider),
                clock.Object);
            await reopenedMigration.MigrateAsync();
            var reopenedConnection = await reopened.GetConnectionAsync();

            Assert.Empty(
                await reopenedConnection.Table<ConversionRecord>().ToListAsync());
            Assert.Empty(
                await reopenedConnection.Table<SavedCurrencyPair>().ToListAsync());
            Assert.Empty(
                await reopenedConnection.Table<CurrencyCartItem>().ToListAsync());
            await reopenedConnection.CloseAsync();
        }
        finally
        {
            await legacyConnection.CloseAsync();
            if (currentConnection is not null)
            {
                await currentConnection.CloseAsync();
            }

            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task Migration_CorruptLegacyDatabase_ReturnsWarning()
    {
        var directory = CreateTempDirectory();
        var targetDirectory = Path.Combine(directory, "current");
        var legacyDirectory = Path.Combine(directory, "legacy");
        Directory.CreateDirectory(targetDirectory);
        Directory.CreateDirectory(legacyDirectory);
        await File.WriteAllTextAsync(
            Path.Combine(legacyDirectory, "exchange-rate-lite.db3"),
            "not a sqlite database");
        var provider = new FixedPathProvider(
            targetDirectory,
            legacyDirectory);
        var database = new LocalDatabase(provider);
        var clock = new Mock<IDateTimeProvider>();
        clock.SetupGet(p => p.Now).Returns(new DateTime(2026, 12, 3));

        try
        {
            await database.InitializeAsync();
            var migration = new UserDataMigrationService(
                database,
                provider,
                new FilePreferenceStorage(provider),
                clock.Object);

            var report = await migration.MigrateAsync();

            Assert.True(report.HasWarnings);
            Assert.Contains(
                report.Warnings,
                warning => warning.Contains("旧数据库迁移失败"));
        }
        finally
        {
            var connection = await database.GetConnectionAsync();
            await connection.CloseAsync();
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task Initialization_PathFailure_IsReturnedAsResult()
    {
        var database = new LocalDatabase(new ThrowingPathProvider());
        var service = new ApplicationInitializationService(
            database,
            new Mock<ICurrencyCatalogService>().Object,
            new Mock<IExchangeRateService>().Object,
            new Mock<IRateCacheStorage>().Object,
            new Mock<IDateTimeProvider>().Object);

        var result = await service.InitializeAsync();

        Assert.False(result.Success);
        Assert.Contains("初始化失败", result.Message);
        Assert.Contains("目录不可写", result.Message);
    }

    [Fact]
    public async Task Initialization_UsesStaleCacheAndCleansOnlyPastRetention()
    {
        var database = new Mock<ILocalDatabase>();
        database.Setup(p => p.InitializeAsync()).Returns(Task.CompletedTask);
        var catalog = new Mock<ICurrencyCatalogService>();
        catalog.Setup(p => p.GetCurrenciesAsync(
                false,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                new Currency { Code = "CNY", DisplayName = "人民币" }
            ]);
        var rates = new Mock<IExchangeRateService>();
        rates.Setup(p => p.GetLatestAsync(
                "CNY",
                false,
                It.IsAny<CancellationToken>(),
                true))
            .ReturnsAsync(new ExchangeRateSnapshot
            {
                BaseCurrency = "CNY",
                DataDate = new DateOnly(2026, 12, 3),
                FetchedAt = new DateTime(2026, 12, 3, 10, 0, 0),
                IsFromCache = true,
                IsStale = true,
                Rates = new Dictionary<string, decimal> { ["USD"] = 0.15m }
            });
        rates.Setup(p => p.GetLatestAsync(
                "CNY",
                true,
                It.IsAny<CancellationToken>(),
                false))
            .ReturnsAsync(new ExchangeRateSnapshot
            {
                BaseCurrency = "CNY",
                DataDate = new DateOnly(2026, 12, 3),
                FetchedAt = new DateTime(2026, 12, 3, 12, 0, 0),
                Rates = new Dictionary<string, decimal> { ["USD"] = 0.15m }
            });
        var cache = new Mock<IRateCacheStorage>();
        cache.Setup(p => p.DeleteExpiredBeforeAsync(
                It.IsAny<DateTime>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(2);
        var clock = new Mock<IDateTimeProvider>();
        clock.SetupGet(p => p.Now)
            .Returns(new DateTime(2026, 12, 3, 12, 0, 0));
        var service = new ApplicationInitializationService(
            database.Object,
            catalog.Object,
            rates.Object,
            cache.Object,
            clock.Object);

        var result = await service.InitializeAsync();

        Assert.True(result.Success);
        Assert.Contains("缓存", result.Message);
        Assert.Contains("后台", result.Message);
        Assert.Contains("过期", result.Message);
        Assert.DoesNotContain("网络暂不可用", result.Message);
        cache.Verify(
            p => p.DeleteExpiredBeforeAsync(
                new DateTime(2026, 11, 3, 12, 0, 0),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task Initialization_OfflineWithExpiredCache_KeepsCacheAndSucceeds()
    {
        var directory = CreateTempDirectory();
        var database = new LocalDatabase(new FixedPathProvider(directory));
        var connection = await database.GetConnectionAsync();
        var now = new DateTime(2026, 12, 3, 12, 0, 0);
        var clock = new Mock<IDateTimeProvider>();
        clock.SetupGet(p => p.Now).Returns(now);
        var cache = new RateCacheStorage(database);
        var client = new Mock<IFinancialDataClient>();
        client.Setup(p => p.GetLatestAsync(
                "CNY",
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("offline"));
        var rates = new ExchangeRateService(client.Object, cache, clock.Object);
        var catalog = new Mock<ICurrencyCatalogService>();
        catalog.Setup(p => p.GetCurrenciesAsync(
                false,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                new Currency { Code = "CNY", DisplayName = "人民币" }
            ]);
        var service = new ApplicationInitializationService(
            database,
            catalog.Object,
            rates,
            cache,
            clock.Object);
        var snapshot = new ExchangeRateSnapshot
        {
            BaseCurrency = "CNY",
            DataDate = new DateOnly(2026, 12, 1),
            FetchedAt = now.AddDays(-2),
            Rates = new Dictionary<string, decimal> { ["USD"] = 0.15m }
        };

        try
        {
            await cache.SaveAsync(new RateCacheRecord
            {
                CacheKey = "latest:v2:CNY",
                Payload = System.Text.Json.JsonSerializer.Serialize(snapshot),
                DataDate = snapshot.DataDate.ToDateTime(TimeOnly.MinValue),
                FetchedAt = snapshot.FetchedAt,
                ExpiresAt = now.AddDays(-1)
            });

            var result = await service.InitializeAsync();

            Assert.True(result.Success);
            Assert.Contains("过期缓存", result.Message);
            Assert.NotNull(await cache.GetAsync("latest:v2:CNY"));
        }
        finally
        {
            await connection.CloseAsync();
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task Initialization_WithoutUsableCacheAndNetwork_ReturnsFailure()
    {
        var database = new Mock<ILocalDatabase>();
        database.Setup(p => p.InitializeAsync()).Returns(Task.CompletedTask);
        var catalog = new Mock<ICurrencyCatalogService>();
        catalog.Setup(p => p.GetCurrenciesAsync(
                false,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                new Currency { Code = "CNY", DisplayName = "人民币", IsKnown = true }
            ]);
        var rates = new Mock<IExchangeRateService>();
        rates.Setup(p => p.GetLatestAsync(
                "CNY",
                false,
                It.IsAny<CancellationToken>(),
                true))
            .ThrowsAsync(new HttpRequestException("offline"));
        var cache = new Mock<IRateCacheStorage>();
        cache.Setup(p => p.DeleteExpiredBeforeAsync(
                It.IsAny<DateTime>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);
        var clock = new Mock<IDateTimeProvider>();
        clock.SetupGet(p => p.Now).Returns(new DateTime(2026, 12, 3));
        var service = new ApplicationInitializationService(
            database.Object,
            catalog.Object,
            rates.Object,
            cache.Object,
            clock.Object);

        var result = await service.InitializeAsync();

        Assert.False(result.Success);
        Assert.Contains("offline", result.Message);
    }

    private static async Task CreateNumericTablesAsync(SQLiteAsyncConnection connection)
    {
        await connection.ExecuteAsync("""
            CREATE TABLE conversion_history (
                Id INTEGER PRIMARY KEY AUTOINCREMENT, BaseCurrency TEXT, QuoteCurrency TEXT,
                Amount FLOAT, Rate FLOAT, Result FLOAT, CreatedAt INTEGER
            )
            """);
        await connection.ExecuteAsync("""
            CREATE TABLE currency_cart_item (
                Id INTEGER PRIMARY KEY AUTOINCREMENT, Label TEXT, CurrencyCode TEXT,
                UnitPrice FLOAT, Quantity FLOAT, SortOrder INTEGER, CreatedAt INTEGER
            )
            """);
    }

    private static string CreateTempDirectory()
    {
        var path = Path.Combine(
            Path.GetTempPath(),
            "exchange-rate-lite-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private sealed class FixedPathProvider : IAppPathProvider
    {
        private readonly IReadOnlyList<string> _legacyLocalFolders;

        public FixedPathProvider(
            string localFolder,
            params string[] legacyLocalFolders)
        {
            LocalFolder = localFolder;
            _legacyLocalFolders = legacyLocalFolders;
        }

        public string LocalFolder { get; }

        public string GetLocalFilePath(string fileName) =>
            Path.Combine(LocalFolder, fileName);

        public IReadOnlyList<string> GetLegacyLocalFilePaths(
            string fileName) =>
            _legacyLocalFolders
                .Select(folder => Path.Combine(folder, fileName))
                .ToList();
    }

    private sealed class ThrowingPathProvider : IAppPathProvider
    {
        public string LocalFolder =>
            throw new IOException("目录不可写");

        public string GetLocalFilePath(string fileName) =>
            throw new IOException("目录不可写");

        public IReadOnlyList<string> GetLegacyLocalFilePaths(
            string fileName) =>
            [];
    }

    private sealed class IndexRecord
    {
        public string Name { get; set; } = string.Empty;
    }
}
