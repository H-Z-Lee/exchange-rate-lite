using ExchangeRateLite.Library.Models;
using ExchangeRateLite.Library.Services;
using ExchangeRateLite.Library.ViewModels;
using Moq;

namespace ExchangeRateLite.UnitTest.ViewModels;

public class CoreViewModelsTest
{
    [Fact]
    public void MainViewModel_PushAndGoBack()
    {
        var navigation = new Mock<IMenuNavigationService>();
        var viewModel = new MainViewModel(navigation.Object);
        var first = new Mock<ViewModelBase>().Object;
        var second = new Mock<ViewModelBase>().Object;

        viewModel.SetMenuAndContent(MenuNavigationConstant.ConverterView, first);
        viewModel.PushContent(second);
        Assert.Equal(2, viewModel.ContentStack.Count);
        Assert.True(viewModel.CanGoBack);

        viewModel.GoBack();
        Assert.Same(first, viewModel.Content);
        Assert.False(viewModel.CanGoBack);
    }

    [Fact]
    public async Task InitializationViewModel_MigrationWarningRequiresContinue()
    {
        var initialization = new Mock<IApplicationInitializationService>();
        initialization.Setup(p => p.InitializeAsync(
                It.IsAny<Action<string>?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new InitializationResult
            {
                Success = true,
                Message = "初始化完成",
                WarningMessage = "旧数据库迁移失败"
            });
        var rootNavigation = new Mock<IRootNavigationService>();
        var menuNavigation = new Mock<IMenuNavigationService>();
        var clock = new Mock<IDateTimeProvider>();
        clock.SetupGet(p => p.Now).Returns(new DateTime(2026, 12, 3));
        var viewModel = new InitializationViewModel(
            initialization.Object,
            rootNavigation.Object,
            menuNavigation.Object,
            clock.Object);

        await viewModel.InitializeAsync();

        Assert.True(viewModel.HasWarning);
        Assert.Contains("旧数据库迁移失败", viewModel.WarningMessage);
        rootNavigation.Verify(
            p => p.NavigateTo(It.IsAny<string>()),
            Times.Never);

        viewModel.ContinueCommand.Execute(null);

        rootNavigation.Verify(
            p => p.NavigateTo(RootNavigationConstant.MainView),
            Times.Once);
        menuNavigation.Verify(
            p => p.NavigateTo(
                MenuNavigationConstant.ConverterView,
                null),
            Times.Once);
    }

    [Fact]
    public void MainViewModel_NavigateMenu_InvokesService()
    {
        var navigation = new Mock<IMenuNavigationService>();
        var viewModel = new MainViewModel(navigation.Object);
        var item = viewModel.MenuItems.First(p =>
            p.View == MenuNavigationConstant.SettingsView);

        viewModel.NavigateMenu(item);

        navigation.Verify(
            p => p.NavigateTo(MenuNavigationConstant.SettingsView, null),
            Times.Once);
    }

    [Fact]
    public void MainViewModel_NavigationCancelsPreviousPageOperation()
    {
        var viewModel = new MainViewModel(
            new Mock<IMenuNavigationService>().Object);
        var first = new OperationProbeViewModel();
        viewModel.SetMenuAndContent(MenuNavigationConstant.ConverterView, first);
        var cancellationToken = first.StartOperation();

        viewModel.PushContent(new OperationProbeViewModel());

        Assert.True(cancellationToken.IsCancellationRequested);
    }

    [Fact]
    public async Task Converter_ParameterInjection_AppliesBeforeViewLoad()
    {
        var catalog = new Mock<ICurrencyCatalogService>();
        catalog.Setup(p => p.GetCurrenciesAsync(false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CommonCurrencies());
        var preferences = new Mock<IPreferenceStorage>();
        preferences.Setup(p => p.GetPreferencesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AppPreferences());
        var savedPairs = new Mock<ISavedPairStorage>();
        savedPairs.Setup(p => p.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        var viewModel = new ConverterViewModel(
            catalog.Object,
            new Mock<IExchangeRateService>().Object,
            new ConversionService(),
            new Mock<IConversionHistoryStorage>().Object,
            savedPairs.Object,
            preferences.Object,
            new Mock<IClipboardService>().Object,
            new Mock<IContentNavigationService>().Object,
            new Mock<IDateTimeProvider>().Object);

        viewModel.SetParameter(new CurrencyPairParameter(
            new CurrencyPair("USD", "EUR"),
            1.2345m));
        await viewModel.InitializeAsync();

        Assert.Equal("USD", viewModel.SelectedBaseCurrency?.Code);
        Assert.Equal("EUR", viewModel.SelectedQuoteCurrency?.Code);
        Assert.Equal("1.2345", viewModel.AmountText);
    }

    [Fact]
    public async Task ComparisonViewModel_InvalidParameter_ShowsErrorAfterLoad()
    {
        var catalog = new Mock<ICurrencyCatalogService>();
        catalog.Setup(p => p.GetCurrenciesAsync(false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CommonCurrencies());
        var clock = new Mock<IDateTimeProvider>();
        clock.SetupGet(p => p.Today).Returns(new DateOnly(2026, 12, 3));
        var viewModel = new ComparisonViewModel(
            catalog.Object,
            new Mock<IExchangeRateService>().Object,
            new TrendAnalysisService(),
            clock.Object);

        viewModel.SetParameter("invalid");
        await viewModel.InitializeAsync();

        Assert.True(viewModel.HasError);
        Assert.Contains("无效", viewModel.ErrorMessage);
    }

    [Fact]
    public async Task ReverseSearchViewModel_InvalidParameter_ShowsErrorAfterLoad()
    {
        var catalog = new Mock<ICurrencyCatalogService>();
        catalog.Setup(p => p.GetCurrenciesAsync(false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CommonCurrencies());
        var preferences = new Mock<IPreferenceStorage>();
        preferences.Setup(p => p.GetPreferencesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AppPreferences());
        var viewModel = new ReverseSearchViewModel(
            catalog.Object,
            new Mock<IExchangeRateService>().Object,
            new ReverseRateSearchService(),
            new Mock<IContentNavigationService>().Object,
            new Mock<IMenuNavigationService>().Object,
            preferences.Object);

        viewModel.SetParameter("invalid");
        await viewModel.InitializeAsync();

        Assert.True(viewModel.HasError);
        Assert.Contains("无效", viewModel.ErrorMessage);
    }

    [Fact]
    public async Task Converter_LoadAndConvert_RecordsHistory()
    {
        var currencies = CommonCurrencies();
        var catalog = new Mock<ICurrencyCatalogService>();
        catalog.Setup(p => p.GetCurrenciesAsync(false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(currencies);
        var rates = new Mock<IExchangeRateService>();
        rates.Setup(p => p.GetLatestAsync(
                "CNY",
                false,
                It.IsAny<CancellationToken>(),
                false))
            .ReturnsAsync(new ExchangeRateSnapshot
            {
                BaseCurrency = "CNY",
                DataDate = new DateOnly(2026, 11, 27),
                Rates = new Dictionary<string, decimal> { ["USD"] = 0.14m }
            });
        var history = new Mock<IConversionHistoryStorage>();
        var preferences = new Mock<IPreferenceStorage>();
        preferences.Setup(p => p.GetPreferencesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AppPreferences());
        var clock = new Mock<IDateTimeProvider>();
        clock.SetupGet(p => p.Now).Returns(new DateTime(2026, 11, 28, 9, 0, 0));
        var savedPairs = new Mock<ISavedPairStorage>();
        savedPairs.Setup(p => p.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var viewModel = new ConverterViewModel(
            catalog.Object,
            rates.Object,
            new ConversionService(),
            history.Object,
            savedPairs.Object,
            preferences.Object,
            new Mock<IClipboardService>().Object,
            new Mock<IContentNavigationService>().Object,
            clock.Object);
        await viewModel.InitializeAsync();
        viewModel.AmountText = "100";
        await viewModel.ConvertAsync();

        Assert.Contains("14.00", viewModel.ResultText);
        history.Verify(
            p => p.AddAsync(It.IsAny<ConversionRecord>(), It.IsAny<CancellationToken>()),
            Times.Once);

        viewModel.SetParameter(new CurrencyPairParameter(
            new CurrencyPair("USD", "EUR"),
            25m));

        Assert.Equal("—", viewModel.ResultText);
        Assert.Equal("25", viewModel.AmountText);
    }

    [Fact]
    public async Task Converter_InvalidAmount_ShowsError()
    {
        var catalog = new Mock<ICurrencyCatalogService>();
        catalog.Setup(p => p.GetCurrenciesAsync(false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CommonCurrencies());
        var preferences = new Mock<IPreferenceStorage>();
        preferences.Setup(p => p.GetPreferencesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AppPreferences());
        var savedPairs = new Mock<ISavedPairStorage>();
        savedPairs.Setup(p => p.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        var viewModel = new ConverterViewModel(
            catalog.Object,
            new Mock<IExchangeRateService>().Object,
            new ConversionService(),
            new Mock<IConversionHistoryStorage>().Object,
            savedPairs.Object,
            preferences.Object,
            new Mock<IClipboardService>().Object,
            new Mock<IContentNavigationService>().Object,
            new Mock<IDateTimeProvider>().Object);
        await viewModel.InitializeAsync();
        viewModel.AmountText = "-10";

        await viewModel.ConvertAsync();

        Assert.True(viewModel.HasError);
    }

    [Fact]
    public async Task Converter_RetryCommand_RecoversCatalogLoadFailure()
    {
        var catalog = new Mock<ICurrencyCatalogService>();
        catalog.SetupSequence(p => p.GetCurrenciesAsync(
                false,
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("temporary failure"))
            .ReturnsAsync(CommonCurrencies());
        var preferences = new Mock<IPreferenceStorage>();
        preferences.Setup(p => p.GetPreferencesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AppPreferences());
        var savedPairs = new Mock<ISavedPairStorage>();
        savedPairs.Setup(p => p.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        var viewModel = new ConverterViewModel(
            catalog.Object,
            new Mock<IExchangeRateService>().Object,
            new ConversionService(),
            new Mock<IConversionHistoryStorage>().Object,
            savedPairs.Object,
            preferences.Object,
            new Mock<IClipboardService>().Object,
            new Mock<IContentNavigationService>().Object,
            new Mock<IDateTimeProvider>().Object);

        await viewModel.InitializeAsync();
        Assert.True(viewModel.HasError);

        await viewModel.RetryCommand.ExecuteAsync(null);

        Assert.False(viewModel.HasError);
        Assert.NotEmpty(viewModel.Currencies);
        Assert.NotNull(viewModel.SelectedBaseCurrency);
    }

    [Fact]
    public async Task Converter_CopyFailure_DoesNotReportSuccess()
    {
        var catalog = new Mock<ICurrencyCatalogService>();
        catalog.Setup(p => p.GetCurrenciesAsync(false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CommonCurrencies());
        var preferences = new Mock<IPreferenceStorage>();
        preferences.Setup(p => p.GetPreferencesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AppPreferences());
        var savedPairs = new Mock<ISavedPairStorage>();
        savedPairs.Setup(p => p.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        var rates = new Mock<IExchangeRateService>();
        rates.Setup(p => p.GetLatestAsync(
                "CNY",
                false,
                It.IsAny<CancellationToken>(),
                false))
            .ReturnsAsync(new ExchangeRateSnapshot
            {
                BaseCurrency = "CNY",
                Rates = new Dictionary<string, decimal> { ["USD"] = 0.15m }
            });
        var clipboard = new Mock<IClipboardService>();
        clipboard.Setup(p => p.SetTextAsync(It.IsAny<string>()))
            .ReturnsAsync(false);
        var clock = new Mock<IDateTimeProvider>();
        clock.SetupGet(p => p.Now).Returns(DateTime.Now);
        var viewModel = new ConverterViewModel(
            catalog.Object,
            rates.Object,
            new ConversionService(),
            new Mock<IConversionHistoryStorage>().Object,
            savedPairs.Object,
            preferences.Object,
            clipboard.Object,
            new Mock<IContentNavigationService>().Object,
            clock.Object);
        await viewModel.InitializeAsync();
        await viewModel.ConvertAsync();

        await viewModel.CopyResultAsync();

        Assert.Contains("无法访问剪贴板", viewModel.SaveStatus);
        Assert.False(viewModel.SaveStatusIsSuccess);
    }

    [Fact]
    public async Task ReverseSearchViewModel_GroupsResults()
    {
        var currencies = CommonCurrencies();
        var catalog = new Mock<ICurrencyCatalogService>();
        catalog.Setup(p => p.GetCurrenciesAsync(false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(currencies);
        var rates = new Mock<IExchangeRateService>();
        rates.Setup(p => p.GetLatestAsync(
                "CNY",
                false,
                It.IsAny<CancellationToken>(),
                false))
            .ReturnsAsync(new ExchangeRateSnapshot
            {
                BaseCurrency = "CNY",
                Rates = new Dictionary<string, decimal>
                {
                    ["USD"] = 100m,
                    ["JPY"] = 99.9m
                }
            });
        var preferences = new Mock<IPreferenceStorage>();
        preferences.Setup(p => p.GetPreferencesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AppPreferences());
        var viewModel = new ReverseSearchViewModel(
            catalog.Object,
            rates.Object,
            new ReverseRateSearchService(),
            new Mock<IContentNavigationService>().Object,
            new Mock<IMenuNavigationService>().Object,
            preferences.Object);
        await viewModel.InitializeAsync();
        viewModel.SelectedBaseCurrency = currencies.Single(p => p.Code == "CNY");
        viewModel.BaseAmountText = "1";
        viewModel.TargetAmountText = "100";
        viewModel.SelectedTolerance = viewModel.ToleranceOptions[1];

        await viewModel.SearchAsync();

        Assert.Equal(2, viewModel.Hits.Count);
        Assert.True(viewModel.HasHits);
        Assert.NotEmpty(viewModel.NoExactMessage);

        viewModel.TargetAmountText = "101";

        Assert.Empty(viewModel.Hits);
        Assert.False(viewModel.HasHits);
        Assert.Empty(viewModel.NoExactMessage);
    }

    [Fact]
    public async Task ComparisonViewModel_RejectsLessThanTwoTargets()
    {
        var currencies = CommonCurrencies();
        var catalog = new Mock<ICurrencyCatalogService>();
        catalog.Setup(p => p.GetCurrenciesAsync(false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(currencies);
        var viewModel = new ComparisonViewModel(
            catalog.Object,
            new Mock<IExchangeRateService>().Object,
            new TrendAnalysisService(),
            new Mock<IDateTimeProvider>().Object);
        await viewModel.InitializeAsync();
        viewModel.SelectedBaseCurrency = currencies.Single(p => p.Code == "CNY");
        viewModel.Target1 = currencies.Single(p => p.Code == "USD");
        viewModel.Target2 = null;
        viewModel.Target3 = null;

        await viewModel.CompareAsync();

        Assert.True(viewModel.HasError);
    }

    [Fact]
    public async Task HistoryViewModel_LoadsAndFiltersEmptyState()
    {
        var storage = new Mock<IConversionHistoryStorage>();
        storage.Setup(p => p.GetRecentAsync(200, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        var preferences = new Mock<IPreferenceStorage>();
        preferences.Setup(p => p.GetPreferencesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AppPreferences());
        var viewModel = new HistoryViewModel(
            storage.Object,
            preferences.Object,
            new Mock<IMenuNavigationService>().Object,
            new Mock<IAlertService>().Object);

        await viewModel.InitializeAsync();

        Assert.True(viewModel.IsEmpty);
    }

    [Fact]
    public async Task ComparisonViewModel_WithTwoTargets_CreatesNormalizedSeries()
    {
        var currencies = CommonCurrencies();
        var catalog = new Mock<ICurrencyCatalogService>();
        catalog.Setup(p => p.GetCurrenciesAsync(false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(currencies);
        var clock = new Mock<IDateTimeProvider>();
        clock.SetupGet(p => p.Today).Returns(new DateOnly(2026, 11, 28));
        var rates = new Mock<IExchangeRateService>();
        rates.Setup(p => p.GetRangeAsync(
                "CNY",
                It.IsAny<DateOnly>(),
                It.IsAny<DateOnly>(),
                false,
                It.IsAny<CancellationToken>(),
                It.IsAny<IReadOnlyCollection<string>>()))
            .ReturnsAsync(new RateRangeSnapshot
            {
                BaseCurrency = "CNY",
                Items =
                [
                    new RateDateSnapshot
                    {
                        Date = new DateOnly(2026, 11, 26),
                        Rates = new() { ["USD"] = 0.14m, ["EUR"] = 0.13m }
                    },
                    new RateDateSnapshot
                    {
                        Date = new DateOnly(2026, 11, 27),
                        Rates = new() { ["USD"] = 0.15m, ["EUR"] = 0.12m }
                    }
                ]
            });
        var viewModel = new ComparisonViewModel(
            catalog.Object,
            rates.Object,
            new TrendAnalysisService(),
            clock.Object);
        await viewModel.InitializeAsync();
        viewModel.SelectedBaseCurrency = currencies.Single(p => p.Code == "CNY");
        viewModel.Target1 = currencies.Single(p => p.Code == "USD");
        viewModel.Target2 = currencies.Single(p => p.Code == "EUR");
        viewModel.Target3 = null;

        await viewModel.CompareAsync();

        Assert.True(viewModel.HasComparison);
        Assert.Equal(2, viewModel.Series.Count);
        Assert.Equal(2, viewModel.SummaryRows.Count);
    }

    [Fact]
    public async Task ComparisonViewModel_OnePointSeries_IsNotShownAsValidComparison()
    {
        var currencies = CommonCurrencies();
        var catalog = new Mock<ICurrencyCatalogService>();
        catalog.Setup(p => p.GetCurrenciesAsync(false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(currencies);
        var clock = new Mock<IDateTimeProvider>();
        clock.SetupGet(p => p.Today).Returns(new DateOnly(2026, 11, 28));
        var rates = new Mock<IExchangeRateService>();
        rates.Setup(p => p.GetRangeAsync(
                "CNY",
                It.IsAny<DateOnly>(),
                It.IsAny<DateOnly>(),
                false,
                It.IsAny<CancellationToken>(),
                It.IsAny<IReadOnlyCollection<string>>()))
            .ReturnsAsync(new RateRangeSnapshot
            {
                BaseCurrency = "CNY",
                Items =
                [
                    new RateDateSnapshot
                    {
                        Date = new DateOnly(2026, 11, 28),
                        Rates = new() { ["USD"] = 0.15m, ["EUR"] = 0.13m }
                    }
                ]
            });
        var viewModel = new ComparisonViewModel(
            catalog.Object,
            rates.Object,
            new TrendAnalysisService(),
            clock.Object);

        await viewModel.InitializeAsync();

        Assert.False(viewModel.HasComparison);
        Assert.Contains("两个以上数据点", viewModel.StatusText);
    }

    [Fact]
    public async Task SettingsViewModel_Save_PersistsPreferences()
    {
        var currencies = CommonCurrencies();
        var catalog = new Mock<ICurrencyCatalogService>();
        catalog.Setup(p => p.GetCurrenciesAsync(false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(currencies);
        var preferences = new Mock<IPreferenceStorage>();
        preferences.Setup(p => p.GetPreferencesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AppPreferences
            {
                CachePolicy = "manual"
            });
        var viewModel = new SettingsViewModel(
            catalog.Object,
            preferences.Object,
            new Mock<IRateCacheStorage>().Object,
            new Mock<IConversionHistoryStorage>().Object,
            new Mock<ICurrencyCartService>().Object,
            new Mock<IConnectivityService>().Object,
            new Mock<IAlertService>().Object);
        await viewModel.InitializeAsync();
        viewModel.DecimalPlaces = 4;

        await viewModel.SaveAsync();

        preferences.Verify(
            p => p.SavePreferencesAsync(
                It.Is<AppPreferences>(value =>
                    value.DecimalPlaces == 4 &&
                    value.DefaultBaseCurrency == "CNY" &&
                    value.CachePolicy == "manual"),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task SettingsViewModel_RefreshCatalog_ForcesCatalogReload()
    {
        var currencies = CommonCurrencies();
        var refreshed = currencies
            .Append(new Currency
            {
                Code = "AED",
                DisplayName = "阿联酋迪拉姆"
            })
            .ToList();
        var catalog = new Mock<ICurrencyCatalogService>();
        catalog.Setup(p => p.GetCurrenciesAsync(false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(currencies);
        catalog.Setup(p => p.RefreshAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CurrencyCatalogRefreshResult
            {
                Currencies = refreshed
            });
        var preferences = new Mock<IPreferenceStorage>();
        preferences.Setup(p => p.GetPreferencesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AppPreferences());
        var cache = new Mock<IRateCacheStorage>();
        cache.Setup(p => p.CountAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(2);
        var viewModel = new SettingsViewModel(
            catalog.Object,
            preferences.Object,
            cache.Object,
            new Mock<IConversionHistoryStorage>().Object,
            new Mock<ICurrencyCartService>().Object,
            new Mock<IConnectivityService>().Object,
            new Mock<IAlertService>().Object);
        await viewModel.InitializeAsync();

        await viewModel.RefreshCatalogCommand.ExecuteAsync(null);

        Assert.Contains(viewModel.Currencies, p => p.Code == "AED");
        catalog.Verify(
            p => p.RefreshAsync(It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task SettingsViewModel_RefreshCatalogFallback_ReportsFailure()
    {
        var currencies = CommonCurrencies();
        var catalog = new Mock<ICurrencyCatalogService>();
        catalog.Setup(p => p.GetCurrenciesAsync(
                false,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(currencies);
        catalog.Setup(p => p.RefreshAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CurrencyCatalogRefreshResult
            {
                Currencies = currencies,
                RefreshFailed = true,
                FallbackReason = "offline"
            });
        var preferences = new Mock<IPreferenceStorage>();
        preferences.Setup(p => p.GetPreferencesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AppPreferences());
        var cache = new Mock<IRateCacheStorage>();
        cache.Setup(p => p.CountAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);
        var viewModel = new SettingsViewModel(
            catalog.Object,
            preferences.Object,
            cache.Object,
            new Mock<IConversionHistoryStorage>().Object,
            new Mock<ICurrencyCartService>().Object,
            new Mock<IConnectivityService>().Object,
            new Mock<IAlertService>().Object);
        await viewModel.InitializeAsync();

        await viewModel.RefreshCatalogCommand.ExecuteAsync(null);

        Assert.Contains("刷新失败", viewModel.StatusText);
        Assert.DoesNotContain("已刷新", viewModel.StatusText);
    }

    [Fact]
    public async Task CartViewModel_SaveItem_DelegatesToCartService()
    {
        var currencies = CommonCurrencies();
        var catalog = new Mock<ICurrencyCatalogService>();
        catalog.Setup(p => p.GetCurrenciesAsync(false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(currencies);
        var rates = new Mock<IExchangeRateService>();
        rates.Setup(p => p.GetLatestAsync(
                "CNY",
                false,
                It.IsAny<CancellationToken>(),
                false))
            .ReturnsAsync(new ExchangeRateSnapshot
            {
                BaseCurrency = "CNY",
                Rates = new Dictionary<string, decimal> { ["USD"] = 7m }
            });
        var cart = new Mock<ICurrencyCartService>();
        cart.Setup(p => p.GetItemsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        cart.Setup(p => p.SaveItemAsync(
                It.IsAny<CurrencyCartItem>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        cart.Setup(p => p.Calculate(
                It.IsAny<IReadOnlyList<CurrencyCartItem>>(),
                It.IsAny<ExchangeRateSnapshot>(),
                It.IsAny<string>()))
            .Returns(new CurrencyCartSummary { SettlementCurrency = "CNY" });
        var preferences = new Mock<IPreferenceStorage>();
        preferences.Setup(p => p.GetPreferencesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AppPreferences());
        var viewModel = new MultiCurrencyCartViewModel(
            catalog.Object,
            rates.Object,
            cart.Object,
            preferences.Object,
            new Mock<IAlertService>().Object);
        await viewModel.InitializeAsync();
        viewModel.ItemCurrency = currencies.Single(p => p.Code == "USD");
        viewModel.ItemLabel = "Hotel";
        viewModel.UnitPriceText = "20";
        viewModel.QuantityText = "2";

        await viewModel.SaveItemAsync();

        cart.Verify(
            p => p.SaveItemAsync(
                It.Is<CurrencyCartItem>(item =>
                    item.Label == "Hotel" &&
                    item.CurrencyCode == "USD" &&
                    item.UnitPrice == 20m &&
                    item.Quantity == 2m),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task CartViewModel_DeletingEditedItem_ResetsEditForm()
    {
        var currencies = CommonCurrencies();
        var catalog = new Mock<ICurrencyCatalogService>();
        catalog.Setup(p => p.GetCurrenciesAsync(false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(currencies);
        var rates = new Mock<IExchangeRateService>();
        rates.Setup(p => p.GetLatestAsync(
                "CNY",
                false,
                It.IsAny<CancellationToken>(),
                false))
            .ReturnsAsync(new ExchangeRateSnapshot
            {
                BaseCurrency = "CNY",
                Rates = new Dictionary<string, decimal> { ["USD"] = 0.15m }
            });
        var items = new List<CurrencyCartItem>
        {
            new()
            {
                Id = 1,
                Label = "Hotel",
                CurrencyCode = "USD",
                UnitPrice = 20m,
                Quantity = 2m
            }
        };
        var cart = new Mock<ICurrencyCartService>();
        cart.Setup(p => p.GetItemsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => items.ToList());
        cart.Setup(p => p.Calculate(
                It.IsAny<IReadOnlyList<CurrencyCartItem>>(),
                It.IsAny<ExchangeRateSnapshot>(),
                It.IsAny<string>()))
            .Returns((
                IReadOnlyList<CurrencyCartItem> source,
                ExchangeRateSnapshot _,
                string settlement) => new CurrencyCartSummary
                {
                    SettlementCurrency = settlement,
                    Lines = source.Select(value => new CurrencyCartLine
                    {
                        Item = value,
                        OriginalSubtotal = value.UnitPrice * value.Quantity,
                        SettlementSubtotal = value.UnitPrice * value.Quantity / 0.15m,
                        IsValid = true
                    }).ToList()
                });
        cart.Setup(p => p.DeleteItemAsync(1, It.IsAny<CancellationToken>()))
            .Callback(() => items.Clear())
            .Returns(Task.CompletedTask);
        var preferences = new Mock<IPreferenceStorage>();
        preferences.Setup(p => p.GetPreferencesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AppPreferences());
        var alert = new Mock<IAlertService>();
        alert.Setup(p => p.ConfirmAsync(
                It.IsAny<string>(),
                It.IsAny<string>()))
            .ReturnsAsync(true);
        var viewModel = new MultiCurrencyCartViewModel(
            catalog.Object,
            rates.Object,
            cart.Object,
            preferences.Object,
            alert.Object);
        await viewModel.InitializeAsync();
        var row = Assert.Single(viewModel.Lines);
        viewModel.EditItem(row);

        await viewModel.DeleteItemAsync(row);

        Assert.False(viewModel.IsEditing);
        Assert.Equal(string.Empty, viewModel.UnitPriceText);
        Assert.Equal("1", viewModel.QuantityText);
        Assert.Empty(viewModel.Lines);
    }

    [Fact]
    public async Task WatchlistViewModel_AddPair_DelegatesToStorage()
    {
        var currencies = CommonCurrencies();
        var catalog = new Mock<ICurrencyCatalogService>();
        catalog.Setup(p => p.GetCurrenciesAsync(false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(currencies);
        var rates = new Mock<IExchangeRateService>();
        rates.Setup(p => p.GetLatestAsync(
                "CNY",
                false,
                It.IsAny<CancellationToken>(),
                false))
            .ReturnsAsync(new ExchangeRateSnapshot
            {
                BaseCurrency = "CNY",
                Rates = new Dictionary<string, decimal> { ["USD"] = 0.14m }
            });
        var storage = new Mock<ISavedPairStorage>();
        storage.Setup(p => p.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        var viewModel = new WatchlistViewModel(
            catalog.Object,
            rates.Object,
            storage.Object,
            new Mock<IContentNavigationService>().Object,
            new Mock<IMenuNavigationService>().Object,
            new Mock<IAlertService>().Object);
        await viewModel.InitializeAsync();

        await viewModel.AddPairAsync();

        storage.Verify(
            p => p.AddAsync(
                It.Is<CurrencyPair>(pair =>
                    pair.BaseCurrency == "CNY" &&
                    pair.QuoteCurrency == "USD"),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task RateBoardViewModel_OpensParameterizedComparisonThroughContentNavigation()
    {
        var currencies = CommonCurrencies();
        var contentNavigation = new Mock<IContentNavigationService>();
        var preferences = new Mock<IPreferenceStorage>();
        preferences.Setup(p => p.GetPreferencesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AppPreferences());
        var viewModel = new RateBoardViewModel(
            new Mock<ICurrencyCatalogService>().Object,
            new Mock<IExchangeRateService>().Object,
            new Mock<ICurrencyStrengthService>().Object,
            new Mock<ISavedPairStorage>().Object,
            preferences.Object,
            contentNavigation.Object,
            new Mock<IMenuNavigationService>().Object,
            new Mock<IDateTimeProvider>().Object);
        viewModel.SelectedBaseCurrency =
            currencies.Single(p => p.Code == "CNY");
        viewModel.RateRows.Add(new RateBoardRow
        {
            Currency = currencies.Single(p => p.Code == "USD")
        });
        viewModel.RateRows.Add(new RateBoardRow
        {
            Currency = currencies.Single(p => p.Code == "EUR")
        });

        await viewModel.OpenComparisonCommand.ExecuteAsync(null);

        contentNavigation.Verify(
            p => p.NavigateTo(
                ContentNavigationConstant.ComparisonView,
                It.Is<ComparisonParameter>(parameter =>
                    parameter.BaseCurrency == "CNY" &&
                    parameter.QuoteCurrencies.SequenceEqual(
                        new[] { "USD", "EUR" }))),
            Times.Once);
    }

    private static IReadOnlyList<Currency> CommonCurrencies() =>
    [
        new() { Code = "CNY", DisplayName = "人民币" },
        new() { Code = "USD", DisplayName = "美元" },
        new() { Code = "EUR", DisplayName = "欧元" },
        new() { Code = "JPY", DisplayName = "日元", DecimalDigits = 0 }
    ];

    private sealed class OperationProbeViewModel : ViewModelBase
    {
        public CancellationToken StartOperation() => BeginOperation().Token;
    }
}
