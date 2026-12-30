using ExchangeRateLite.Library.Models;
using ExchangeRateLite.Library.Services;

namespace ExchangeRateLite.UnitTest.Services;

public class FilePreferenceStorageTest
{
    [Fact]
    public async Task SaveAndLoad_RoundTripsThroughInjectedPath()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "exchange-rate-lite-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);

        try
        {
            var storage = new FilePreferenceStorage(
                new FixedPathProvider(directory));
            await storage.SavePreferencesAsync(new AppPreferences
            {
                DefaultBaseCurrency = "USD",
                DefaultQuoteCurrency = "JPY",
                DecimalPlaces = 4
            });

            var loaded = await storage.GetPreferencesAsync();

            Assert.Equal("USD", loaded.DefaultBaseCurrency);
            Assert.Equal("JPY", loaded.DefaultQuoteCurrency);
            Assert.Equal(4, loaded.DecimalPlaces);
            Assert.False(File.Exists(
                Path.Combine(directory, "preferences.json.tmp")));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task InvalidJson_FallsBackToDefaults()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "exchange-rate-lite-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);

        try
        {
            await File.WriteAllTextAsync(
                Path.Combine(directory, "preferences.json"),
                "{broken");
            var storage = new FilePreferenceStorage(
                new FixedPathProvider(directory));

            var preferences = await storage.GetPreferencesAsync();

            Assert.Equal("CNY", preferences.DefaultBaseCurrency);
            Assert.Equal("USD", preferences.DefaultQuoteCurrency);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task AppLogger_WritesExceptionDetails()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "exchange-rate-lite-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);

        try
        {
            var logger = new FileAppLogger(
                new FixedPathProvider(directory));

            await logger.ErrorAsync(
                "unit-test",
                new InvalidOperationException("expected failure"));

            var log = File.ReadAllText(
                Path.Combine(directory, "app.log"));
            Assert.Contains("unit-test", log);
            Assert.Contains("expected failure", log);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    private sealed class FixedPathProvider : IAppPathProvider
    {
        public FixedPathProvider(string localFolder)
        {
            LocalFolder = localFolder;
        }

        public string LocalFolder { get; }

        public string GetLocalFilePath(string fileName) =>
            Path.Combine(LocalFolder, fileName);

        public IReadOnlyList<string> GetLegacyLocalFilePaths(
            string fileName) =>
            [];
    }
}
