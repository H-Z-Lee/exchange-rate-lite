using ExchangeRateLite.Library.Models;
using ExchangeRateLite.Library.Services;
using Moq;

namespace ExchangeRateLite.UnitTest.Services;

public sealed class LocalDataWorkflowTest
{
    [Fact]
    public async Task CurrencyMetadata_ReplacementPersistsAcrossDatabaseReopen()
    {
        var directory = CreateTempDirectory();
        var firstDatabase = new LocalDatabase(new FixedPathProvider(directory));
        LocalDatabase? secondDatabase = null;
        try
        {
            var storage = new CurrencyMetadataStorage(firstDatabase);
            await storage.SaveAllAsync([
                new CurrencyMetadata { Code = "USD", DisplayName = "美元" },
                new CurrencyMetadata { Code = "CNY", DisplayName = "人民币" }
            ]);
            Assert.Equal(["CNY", "USD"],
                (await storage.GetAllAsync()).Select(p => p.Code));

            await storage.SaveAllAsync([
                new CurrencyMetadata { Code = "EUR", DisplayName = "欧元" }
            ]);
            await (await firstDatabase.GetConnectionAsync()).CloseAsync();

            secondDatabase = new LocalDatabase(new FixedPathProvider(directory));
            var saved = Assert.Single(await new CurrencyMetadataStorage(secondDatabase).GetAllAsync());
            Assert.Equal("EUR", saved.Code);
            Assert.Equal("欧元", saved.DisplayName);
        }
        finally
        {
            if (secondDatabase is not null)
            {
                await (await secondDatabase.GetConnectionAsync()).CloseAsync();
            }
            await (await firstDatabase.GetConnectionAsync()).CloseAsync();
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task SavedPairs_MoveAndDeleteRemainCorrectAfterReopen()
    {
        var directory = CreateTempDirectory();
        var database = new LocalDatabase(new FixedPathProvider(directory));
        LocalDatabase? reopened = null;
        var clock = new Mock<IDateTimeProvider>();
        clock.SetupGet(p => p.Now).Returns(new DateTime(2026, 12, 25));
        try
        {
            var storage = new SavedPairStorage(database, clock.Object);
            await storage.AddAsync(new CurrencyPair("CNY", "USD"));
            await storage.AddAsync(new CurrencyPair("CNY", "EUR"));
            await storage.AddAsync(new CurrencyPair("USD", "JPY"));
            var original = await storage.GetAllAsync();

            await storage.MoveAsync(original[2].Id, -1);
            Assert.Equal(["CNY/USD", "USD/JPY", "CNY/EUR"],
                (await storage.GetAllAsync()).Select(p => $"{p.BaseCurrency}/{p.QuoteCurrency}"));
            Assert.True(await storage.DeleteAsync(new CurrencyPair("CNY", "EUR")));
            Assert.False(await storage.DeleteAsync(new CurrencyPair("CNY", "EUR")));
            await storage.DeleteAsync(original[2].Id);
            await (await database.GetConnectionAsync()).CloseAsync();

            reopened = new LocalDatabase(new FixedPathProvider(directory));
            var remaining = Assert.Single(await new SavedPairStorage(reopened, clock.Object).GetAllAsync());
            Assert.Equal("CNY", remaining.BaseCurrency);
            Assert.Equal("USD", remaining.QuoteCurrency);
        }
        finally
        {
            if (reopened is not null)
            {
                await (await reopened.GetConnectionAsync()).CloseAsync();
            }
            await (await database.GetConnectionAsync()).CloseAsync();
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task History_DeleteAndClearPersistAcrossDatabaseReopen()
    {
        var directory = CreateTempDirectory();
        var database = new LocalDatabase(new FixedPathProvider(directory));
        LocalDatabase? reopened = null;
        try
        {
            var storage = new ConversionHistoryStorage(database);
            await storage.AddAsync(new ConversionRecord {
                BaseCurrency = "CNY", QuoteCurrency = "USD", Amount = 100m,
                Rate = 0.15m, Result = 15m, CreatedAt = new DateTime(2026, 12, 24)
            });
            await storage.AddAsync(new ConversionRecord {
                BaseCurrency = "CNY", QuoteCurrency = "EUR", Amount = 200m,
                Rate = 0.14m, Result = 28m, CreatedAt = new DateTime(2026, 12, 25)
            });
            var records = await storage.GetRecentAsync();
            Assert.Equal(["EUR", "USD"], records.Select(p => p.QuoteCurrency));
            await storage.DeleteAsync(records[0].Id);
            await (await database.GetConnectionAsync()).CloseAsync();

            reopened = new LocalDatabase(new FixedPathProvider(directory));
            var reopenedStorage = new ConversionHistoryStorage(reopened);
            Assert.Equal("USD", Assert.Single(await reopenedStorage.GetRecentAsync()).QuoteCurrency);
            await reopenedStorage.ClearAsync();
            Assert.Empty(await reopenedStorage.GetRecentAsync());
        }
        finally
        {
            if (reopened is not null)
            {
                await (await reopened.GetConnectionAsync()).CloseAsync();
            }
            await (await database.GetConnectionAsync()).CloseAsync();
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task Cart_AddEditDeleteAndClearPersist()
    {
        var directory = CreateTempDirectory();
        var database = new LocalDatabase(new FixedPathProvider(directory));
        var clock = new Mock<IDateTimeProvider>();
        clock.SetupGet(p => p.Now).Returns(new DateTime(2026, 12, 25));
        try
        {
            var storage = new CurrencyCartService(database, clock.Object);
            Assert.True(await storage.SaveItemAsync(new CurrencyCartItem {
                Label = "Hotel", CurrencyCode = "USD", UnitPrice = 20.25m, Quantity = 2
            }));
            var item = Assert.Single(await storage.GetItemsAsync());
            Assert.Equal(20.25m, item.UnitPrice);
            item.UnitPrice = 25.75m;
            Assert.True(await storage.SaveItemAsync(item));

            var updated = Assert.Single(await storage.GetItemsAsync());
            Assert.Equal(25.75m, updated.UnitPrice);
            await storage.DeleteItemAsync(updated.Id);
            Assert.Empty(await storage.GetItemsAsync());

            await storage.SaveItemAsync(new CurrencyCartItem {
                CurrencyCode = "EUR", UnitPrice = 3m, Quantity = 1
            });
            await storage.ClearAsync();
            Assert.Empty(await storage.GetItemsAsync());
        }
        finally
        {
            await (await database.GetConnectionAsync()).CloseAsync();
            Directory.Delete(directory, true);
        }
    }

    private static string CreateTempDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "exchange-rate-lite-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    private sealed class FixedPathProvider(string localFolder) : IAppPathProvider
    {
        public string LocalFolder => localFolder;
        public string GetLocalFilePath(string fileName) => Path.Combine(localFolder, fileName);
        public IReadOnlyList<string> GetLegacyLocalFilePaths(string fileName) => [];
    }
}
