using System.Text.Json;
using ExchangeRateLite.Library.DTOs;
using ExchangeRateLite.Library.Models;
using ExchangeRateLite.Library.Services;
using Moq;

namespace ExchangeRateLite.UnitTest.Services;

public class CurrencyCatalogServiceTest
{
    [Fact]
    public async Task Catalog_MergesChineseNamesSymbolsAndDecimalDigits()
    {
        var client = new Mock<IFinancialDataClient>();
        client.Setup(p => p.GetCurrenciesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, CurrencyResponseItem>
            {
                ["AED"] = new()
                {
                    IsoCode = "AED",
                    Name = "United Arab Emirates Dirham",
                    Symbol = "د.إ",
                    Type = "currency"
                },
                ["KWD"] = new()
                {
                    IsoCode = "KWD",
                    Name = "Kuwaiti Dinar",
                    Symbol = "KD",
                    Type = "currency"
                },
                ["ZZZ"] = new()
                {
                    IsoCode = "ZZZ",
                    Name = "Test Currency",
                    Symbol = "Z",
                    Type = "currency"
                }
            });
        var storage = new Mock<ICurrencyMetadataStorage>();
        storage.Setup(p => p.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        storage.Setup(p => p.SaveAllAsync(
                It.IsAny<IReadOnlyList<CurrencyMetadata>>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        var service = new CurrencyCatalogService(client.Object, storage.Object);

        var currencies = await service.GetCurrenciesAsync(forceRefresh: true);

        Assert.Equal("阿联酋迪拉姆", currencies.Single(p => p.Code == "AED").DisplayName);
        Assert.Equal(3, currencies.Single(p => p.Code == "KWD").DecimalDigits);
        Assert.Equal("Z", currencies.Single(p => p.Code == "ZZZ").Symbol);
        Assert.Contains(currencies, p => p.Code == "CNY");
    }

    [Fact]
    public async Task Refresh_Timeout_FallsBackToStoredCatalogAndReportsFailure()
    {
        var client = new Mock<IFinancialDataClient>();
        client.Setup(p => p.GetCurrenciesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TaskCanceledException("timeout"));
        var storage = new Mock<ICurrencyMetadataStorage>();
        storage.Setup(p => p.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                new CurrencyMetadata
                {
                    Code = "CNY",
                    DisplayName = "人民币",
                    EnglishName = "Chinese Yuan",
                    Symbol = "¥",
                    DecimalDigits = 2
                }
            ]);
        var service = new CurrencyCatalogService(client.Object, storage.Object);

        var result = await service.RefreshAsync();

        Assert.True(result.RefreshFailed);
        Assert.Contains(result.Currencies, p => p.Code == "CNY");
        Assert.Contains("timeout", result.FallbackReason);
    }

    [Fact]
    public void EmbeddedCurrencyResource_CoversFullFiatCatalog()
    {
        using var stream = typeof(CurrencyCatalogService).Assembly
            .GetManifestResourceStream("currency-names.json");
        Assert.NotNull(stream);
        using var document = JsonDocument.Parse(stream!);
        var entries = document.RootElement;

        Assert.True(entries.EnumerateObject().Count() >= 161);
        var kwd = entries.GetProperty("KWD");
        Assert.Equal("科威特第纳尔", kwd.GetProperty("displayName").GetString());
        Assert.Equal(3, kwd.GetProperty("decimalDigits").GetInt32());
    }
}
