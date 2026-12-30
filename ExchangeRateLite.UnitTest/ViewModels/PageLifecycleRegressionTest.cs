using ExchangeRateLite.Library.Helpers;
using ExchangeRateLite.Library.Models;
using ExchangeRateLite.Library.Services;
using ExchangeRateLite.Library.ViewModels;
using Moq;

namespace ExchangeRateLite.UnitTest.ViewModels;

public class PageLifecycleRegressionTest
{
    [Fact]
    public async Task Converter_SameCurrency_ConvertsAndSavesWithoutRequestingRates()
    {
        var currencies = CreateCurrencies();
        var catalog = new Mock<ICurrencyCatalogService>();
        catalog.Setup(p => p.GetCurrenciesAsync(false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(currencies);
        var rates = new Mock<IExchangeRateService>(MockBehavior.Strict);
        var history = new Mock<IConversionHistoryStorage>();
        var pairs = new Mock<ISavedPairStorage>();
        pairs.Setup(p => p.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        var preferences = new Mock<IPreferenceStorage>();
        preferences.Setup(p => p.GetPreferencesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AppPreferences());
        var converter = new ConverterViewModel(
            catalog.Object, rates.Object, new ConversionService(), history.Object,
            pairs.Object, preferences.Object, Mock.Of<IClipboardService>(),
            Mock.Of<IContentNavigationService>(), new DateTimeProvider());
        converter.SetParameter(new CurrencyPairParameter(new CurrencyPair("USD", "USD"), 12.345m));
        await converter.LoadCommand.ExecuteAsync(null);

        await converter.ConvertCommand.ExecuteAsync(null);

        Assert.False(converter.HasError);
        Assert.Equal("1 USD = 1 USD", converter.RateText);
        Assert.Equal("同币种换算 · 固定汇率 1", converter.DataInfo);
        rates.VerifyNoOtherCalls();
        history.Verify(p => p.AddAsync(
            It.Is<ConversionRecord>(record => record.BaseCurrency == "USD" &&
                record.QuoteCurrency == "USD" && record.Amount == 12.345m &&
                record.Result == 12.345m && record.Rate == 1m),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RateBoard_RangeFailureAfterBaseChange_PreservesOnlyCurrentBaseInformation()
    {
        var currencies = CreateCurrencies();
        var catalog = new Mock<ICurrencyCatalogService>();
        catalog.Setup(p => p.GetCurrenciesAsync(false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(currencies);
        var rates = new Mock<IExchangeRateService>();
        rates.Setup(p => p.GetLatestAsync("CNY", false, It.IsAny<CancellationToken>(), false))
            .ReturnsAsync(new ExchangeRateSnapshot { BaseCurrency = "CNY", Rates = new() { ["USD"] = 0.14m } });
        rates.Setup(p => p.GetLatestAsync("USD", false, It.IsAny<CancellationToken>(), false))
            .ReturnsAsync(new ExchangeRateSnapshot { BaseCurrency = "USD", Rates = new() { ["CNY"] = 7m } });
        var clock = new Mock<IDateTimeProvider>();
        var today = new DateOnly(2026, 11, 27);
        clock.SetupGet(p => p.Today).Returns(today);
        rates.Setup(p => p.GetRangeAsync("CNY", today.AddDays(-6), today, false,
                It.IsAny<CancellationToken>(), It.IsAny<IReadOnlyCollection<string>>()))
            .ReturnsAsync(new RateRangeSnapshot
            {
                BaseCurrency = "CNY",
                Items =
                [
                    new() { Date = today.AddDays(-1), Rates = new() { ["USD"] = 0.13m } },
                    new() { Date = today, Rates = new() { ["USD"] = 0.14m } }
                ]
            });
        var pendingRange = new TaskCompletionSource<RateRangeSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        rates.Setup(p => p.GetRangeAsync("USD", today.AddDays(-6), today, false,
                It.IsAny<CancellationToken>(), It.IsAny<IReadOnlyCollection<string>>()))
            .Returns(pendingRange.Task);
        var pairs = new Mock<ISavedPairStorage>();
        pairs.Setup(p => p.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        var board = new RateBoardViewModel(
            catalog.Object, rates.Object, new CurrencyStrengthService(), pairs.Object,
            Mock.Of<IPreferenceStorage>(), Mock.Of<IContentNavigationService>(),
            Mock.Of<IMenuNavigationService>(), clock.Object);
        await board.LoadCommand.ExecuteAsync(null);
        Assert.Single(board.TopGains);
        Assert.Contains("基准 CNY", board.HeaderDataInfo);

        board.SelectedBaseCurrency = currencies.Single(p => p.Code == "USD");
        Assert.Empty(board.HeaderDataInfo);
        var reload = board.BaseChangedCommand.ExecuteAsync(null);
        Assert.Contains("基准 USD", board.HeaderDataInfo);
        Assert.Contains("正在加载涨跌榜", board.HeaderDataInfo);
        pendingRange.SetException(new HttpRequestException("history unavailable"));
        await reload;

        Assert.Equal(7m, Assert.Single(board.RateRows).Rate);
        Assert.Empty(board.TopGains);
        Assert.Empty(board.TopLosses);
        Assert.False(board.HasStrengthData);
        Assert.Contains("基准 USD", board.HeaderDataInfo);
        Assert.Contains("涨跌榜暂不可用", board.HeaderDataInfo);
        Assert.Contains("加载涨跌榜失败", board.ErrorMessage);
    }

    [Fact]
    public async Task Watchlist_ReturnFromDetail_ReloadsRemovedPair()
    {
        var pairs = new List<SavedCurrencyPair>
        {
            new() { Id = 1, BaseCurrency = "CNY", QuoteCurrency = "USD" }
        };
        var storage = new Mock<ISavedPairStorage>();
        storage.Setup(p => p.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => pairs.ToList());
        storage.Setup(p => p.DeleteAsync(new CurrencyPair("CNY", "USD"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                pairs.Clear();
                return true;
            });
        var rates = new Mock<IExchangeRateService>();
        rates.Setup(p => p.GetLatestAsync("CNY", false, It.IsAny<CancellationToken>(), false))
            .ReturnsAsync(new ExchangeRateSnapshot
            {
                BaseCurrency = "CNY",
                Rates = new() { ["USD"] = 0.14m }
            });
        var catalog = new Mock<ICurrencyCatalogService>();
        catalog.Setup(p => p.GetCurrenciesAsync(false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateCurrencies());
        var menu = Mock.Of<IMenuNavigationService>();
        var watchlist = new WatchlistViewModel(catalog.Object, rates.Object, storage.Object,
            Mock.Of<IContentNavigationService>(), menu, Mock.Of<IAlertService>());
        var detail = new CurrencyDetailViewModel(rates.Object, new TrendAnalysisService(),
            storage.Object, menu, new DateTimeProvider());
        var main = new MainViewModel(menu);

        main.SetMenuAndContent(MenuNavigationConstant.WatchlistView, watchlist);
        await watchlist.LoadCommand.ExecuteAsync(null);
        Assert.Single(watchlist.Rows);
        detail.SetParameter(new CurrencyPairParameter(new CurrencyPair("CNY", "USD")));
        main.PushContent(detail);
        await detail.RemoveSavedPairCommand.ExecuteAsync(null);
        main.GoBack();
        Assert.Same(watchlist, main.Content);
        await watchlist.LoadCommand.ExecuteAsync(null);

        Assert.Empty(watchlist.Rows);
        Assert.True(watchlist.IsEmpty);
    }

    [Fact]
    public async Task Comparison_ChangingBaseTargetsAndPeriodClearsPreviousResult()
    {
        IReadOnlyList<Currency> currencies =
        [
            new() { Code = "CNY" }, new() { Code = "USD" }, new() { Code = "EUR" },
            new() { Code = "JPY" }, new() { Code = "CAD" }
        ];
        var catalog = new Mock<ICurrencyCatalogService>();
        catalog.Setup(p => p.GetCurrenciesAsync(false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(currencies);
        var today = new DateOnly(2026, 12, 7);
        var clock = new Mock<IDateTimeProvider>();
        clock.SetupGet(p => p.Today).Returns(today);
        var range = new RateRangeSnapshot
        {
            Items =
            [
                new() { Date = today.AddDays(-1), Rates = new() { ["USD"] = 0.13m, ["EUR"] = 0.12m, ["JPY"] = 22m, ["CAD"] = 0.19m } },
                new() { Date = today, Rates = new() { ["USD"] = 0.14m, ["EUR"] = 0.13m, ["JPY"] = 23m, ["CAD"] = 0.20m } }
            ]
        };
        var rates = new Mock<IExchangeRateService>();
        rates.Setup(p => p.GetRangeAsync("CNY", today.AddDays(-29), today, false,
                It.IsAny<CancellationToken>(), It.IsAny<IReadOnlyCollection<string>>()))
            .ReturnsAsync(range);
        var pending = new TaskCompletionSource<RateRangeSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        rates.Setup(p => p.GetRangeAsync("CNY", today.AddDays(-6), today, false,
                It.IsAny<CancellationToken>(), It.IsAny<IReadOnlyCollection<string>>()))
            .Returns(pending.Task);
        var comparison = new ComparisonViewModel(
            catalog.Object, rates.Object, new TrendAnalysisService(), clock.Object);
        await comparison.LoadCommand.ExecuteAsync(null);
        Assert.True(comparison.HasComparison);

        comparison.SelectedBaseCurrency = currencies.Single(p => p.Code == "USD");
        AssertCleared();
        comparison.SelectedBaseCurrency = currencies.Single(p => p.Code == "CNY");

        var replacement = currencies.Single(p => p.Code == "CAD");
        foreach (var changeTarget in new Action[]
        {
            () => comparison.Target1 = replacement,
            () => comparison.Target2 = replacement,
            () => comparison.Target3 = replacement
        })
        {
            await comparison.CompareCommand.ExecuteAsync(null);
            Assert.True(comparison.HasComparison);
            changeTarget();
            AssertCleared();
        }

        comparison.Target1 = currencies.Single(p => p.Code == "USD");
        await comparison.CompareCommand.ExecuteAsync(null);
        Assert.True(comparison.HasComparison);
        var refresh = comparison.ChangePeriodCommand.ExecuteAsync("7");
        try
        {
            Assert.True(comparison.IsBusy);
            AssertCleared();
        }
        finally
        {
            pending.SetResult(range);
            await refresh;
        }

        Assert.True(comparison.HasComparison);
        Assert.Contains("7 天", comparison.HeaderDataInfo);

        void AssertCleared()
        {
            Assert.False(comparison.HasComparison);
            Assert.Empty(comparison.Series);
            Assert.Empty(comparison.SummaryRows);
            Assert.Empty(comparison.HeaderDataInfo);
        }
    }

    [Fact]
    public async Task Cart_WithNoRates_CanEditDeleteAndClearLocalItems()
    {
        var items = new List<CurrencyCartItem>
        {
            new() { Id = 1, Label = "Hotel", CurrencyCode = "USD", UnitPrice = 20, Quantity = 1 },
            new() { Id = 2, Label = "Lunch", CurrencyCode = "USD", UnitPrice = 10, Quantity = 2 }
        };
        var storage = new Mock<ICurrencyCartService>();
        ConfigureCartCalculation(storage);
        storage.Setup(p => p.GetItemsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => items.ToList());
        storage.Setup(p => p.SaveItemAsync(It.IsAny<CurrencyCartItem>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((CurrencyCartItem item, CancellationToken _) =>
            {
                items[items.FindIndex(p => p.Id == item.Id)] = item;
                return true;
            });
        storage.Setup(p => p.DeleteItemAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .Callback<int, CancellationToken>((id, _) => items.RemoveAll(p => p.Id == id))
            .Returns(Task.CompletedTask);
        storage.Setup(p => p.ClearAsync(It.IsAny<CancellationToken>()))
            .Callback(items.Clear)
            .Returns(Task.CompletedTask);
        var catalog = new Mock<ICurrencyCatalogService>();
        catalog.Setup(p => p.GetCurrenciesAsync(false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateCurrencies());
        var rates = new Mock<IExchangeRateService>();
        rates.Setup(p => p.GetLatestAsync("CNY", false, It.IsAny<CancellationToken>(), false))
            .ThrowsAsync(new HttpRequestException("offline"));
        var preferences = new Mock<IPreferenceStorage>();
        preferences.Setup(p => p.GetPreferencesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AppPreferences());
        var alerts = new Mock<IAlertService>();
        alerts.Setup(p => p.ConfirmAsync(It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(true);
        var cart = new MultiCurrencyCartViewModel(catalog.Object, rates.Object, storage.Object,
            preferences.Object, alerts.Object);

        await cart.LoadCommand.ExecuteAsync(null);
        Assert.Equal(2, cart.Lines.Count);
        Assert.Equal("—", cart.TotalText);
        Assert.All(cart.Lines, row => Assert.Equal("待结算", row.SettlementText));

        cart.EditItem(cart.Lines[0]);
        cart.UnitPriceText = "25";
        await cart.SaveItemCommand.ExecuteAsync(null);
        Assert.Equal(25m, cart.Lines[0].Line.Item.UnitPrice);
        await cart.DeleteItemCommand.ExecuteAsync(cart.Lines[0]);
        Assert.Equal(2, Assert.Single(cart.Lines).Line.Item.Id);
        await cart.ClearCommand.ExecuteAsync(null);
        Assert.Empty(items);
        Assert.True(cart.IsEmpty);
        Assert.False(cart.HasError);
        rates.Verify(p => p.GetLatestAsync("CNY", false, It.IsAny<CancellationToken>(), false), Times.Exactly(3));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cart_WithoutRates_SettlesItemsAlreadyInSettlementCurrency(bool includeForeignItem)
    {
        var items = new List<CurrencyCartItem>
        {
            new() { Id = 1, CurrencyCode = "CNY", UnitPrice = 20m, Quantity = 2m }
        };
        if (includeForeignItem)
        {
            items.Add(new() { Id = 2, CurrencyCode = "USD", UnitPrice = 10m, Quantity = 1m });
        }

        var catalog = new Mock<ICurrencyCatalogService>();
        catalog.Setup(p => p.GetCurrenciesAsync(false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateCurrencies());
        var rates = new Mock<IExchangeRateService>(MockBehavior.Strict);
        rates.Setup(p => p.GetLatestAsync("CNY", false, It.IsAny<CancellationToken>(), false))
            .ThrowsAsync(new HttpRequestException("offline"));
        var preferences = new Mock<IPreferenceStorage>();
        preferences.Setup(p => p.GetPreferencesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AppPreferences());
        var storage = new Mock<ICurrencyCartService>();
        ConfigureCartCalculation(storage);
        storage.Setup(p => p.GetItemsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(items);
        var cart = new MultiCurrencyCartViewModel(catalog.Object, rates.Object, storage.Object,
            preferences.Object, Mock.Of<IAlertService>());

        await cart.LoadCommand.ExecuteAsync(null);

        Assert.False(cart.HasError);
        Assert.True(cart.Lines[0].Line.IsValid);
        Assert.Equal(40m, cart.Lines[0].Line.SettlementSubtotal);
        Assert.Equal($"{FormattingHelper.FormatAmount(40m, null, 2)} CNY", cart.TotalText);
        Assert.Equal(cart.TotalText, cart.Lines[0].SettlementText);
        Assert.Contains("固定汇率 1", cart.DataInfo);
        Assert.Equal(includeForeignItem, cart.HasInvalidItems);
        if (includeForeignItem)
        {
            Assert.False(cart.Lines[1].Line.IsValid);
            Assert.Equal("未计入", cart.Lines[1].SettlementText);
            Assert.Contains("汇率暂不可用", cart.DataInfo);
        }
        rates.Verify(p => p.GetLatestAsync("CNY", false, It.IsAny<CancellationToken>(), false),
            includeForeignItem ? Times.Once() : Times.Never());
    }

    [Fact]
    public async Task Cart_NavigationCancelsLoadBeforeLateDependencyResultCanUpdatePage()
    {
        var pending = new TaskCompletionSource<IReadOnlyList<Currency>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var catalog = new Mock<ICurrencyCatalogService>();
        var token = CancellationToken.None;
        catalog.Setup(p => p.GetCurrenciesAsync(false, It.IsAny<CancellationToken>()))
            .Callback<bool, CancellationToken>((_, cancellationToken) => token = cancellationToken)
            .Returns(pending.Task);
        var preferences = new Mock<IPreferenceStorage>();
        var cart = new MultiCurrencyCartViewModel(catalog.Object, Mock.Of<IExchangeRateService>(),
            Mock.Of<ICurrencyCartService>(), preferences.Object, Mock.Of<IAlertService>());
        var main = new MainViewModel(Mock.Of<IMenuNavigationService>());
        main.SetMenuAndContent(MenuNavigationConstant.MultiCurrencyCartView, cart);
        var load = cart.LoadCommand.ExecuteAsync(null);

        main.PushContent(Mock.Of<ViewModelBase>());
        Assert.True(token.IsCancellationRequested);
        pending.SetResult(CreateCurrencies());
        await load;

        Assert.Empty(cart.Currencies);
        Assert.False(cart.HasError);
        Assert.False(cart.IsBusy);
        preferences.Verify(p => p.GetPreferencesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    private static IReadOnlyList<Currency> CreateCurrencies() =>
        [new() { Code = "CNY" }, new() { Code = "USD" }];

    private static void ConfigureCartCalculation(Mock<ICurrencyCartService> storage)
    {
        var calculator = new CurrencyCartService(Mock.Of<ILocalDatabase>(), new DateTimeProvider());
        storage.Setup(p => p.Calculate(It.IsAny<IReadOnlyList<CurrencyCartItem>>(),
                It.IsAny<ExchangeRateSnapshot?>(), It.IsAny<string>()))
            .Returns((IReadOnlyList<CurrencyCartItem> items, ExchangeRateSnapshot? rates, string currency) =>
                calculator.Calculate(items, rates, currency));
    }
}
