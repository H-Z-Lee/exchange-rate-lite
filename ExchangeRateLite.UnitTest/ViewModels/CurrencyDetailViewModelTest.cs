using ExchangeRateLite.Library.Models;
using ExchangeRateLite.Library.Services;
using ExchangeRateLite.Library.ViewModels;
using Moq;

namespace ExchangeRateLite.UnitTest.ViewModels;

public sealed class CurrencyDetailViewModelTest
{
    private static readonly DateOnly Today = new(2026, 12, 25);

    [Fact]
    public async Task LoadAndChangePeriod_ShowActualSeriesAndRequestCorrectRange()
    {
        var rates = new Mock<IExchangeRateService>();
        rates.Setup(p => p.GetRangeAsync("CNY", It.IsAny<DateOnly>(), Today,
                false, It.IsAny<CancellationToken>(), It.IsAny<IReadOnlyCollection<string>>()))
            .ReturnsAsync(new RateRangeSnapshot
            {
                BaseCurrency = "CNY",
                Items =
                [
                    new RateDateSnapshot { Date = Today.AddDays(-1), Rates = new() { ["USD"] = 0.10m } },
                    new RateDateSnapshot { Date = Today, Rates = new() { ["USD"] = 0.11m } }
                ]
            });
        var viewModel = CreateViewModel(rates.Object);
        viewModel.SetParameter(new CurrencyPairParameter(new CurrencyPair("CNY", "USD")));

        await viewModel.LoadCommand.ExecuteAsync(null);

        Assert.Equal(2, viewModel.ChartPoints.Count);
        Assert.Equal("走势已更新", viewModel.StatusText);
        Assert.Contains("区间变化", viewModel.SummaryText);
        Assert.Contains("最高", viewModel.RangeText);
        rates.Verify(p => p.GetRangeAsync("CNY", Today.AddDays(-29), Today,
            false, It.IsAny<CancellationToken>(),
            It.Is<IReadOnlyCollection<string>>(quotes => quotes.Count == 1 && quotes.Contains("USD"))),
            Times.Once);

        await viewModel.ChangePeriodCommand.ExecuteAsync("7");

        Assert.True(viewModel.Is7Days);
        rates.Verify(p => p.GetRangeAsync("CNY", Today.AddDays(-6), Today,
            false, It.IsAny<CancellationToken>(),
            It.Is<IReadOnlyCollection<string>>(quotes => quotes.Count == 1 && quotes.Contains("USD"))),
            Times.Once);
    }

    [Fact]
    public async Task OnePoint_ShowsInsufficientDataAndChangingPairClearsOldResult()
    {
        var rates = new Mock<IExchangeRateService>();
        rates.Setup(p => p.GetRangeAsync(It.IsAny<string>(), It.IsAny<DateOnly>(),
                It.IsAny<DateOnly>(), false, It.IsAny<CancellationToken>(),
                It.IsAny<IReadOnlyCollection<string>>()))
            .ReturnsAsync(new RateRangeSnapshot
            {
                BaseCurrency = "CNY",
                Items = [new RateDateSnapshot { Date = Today, Rates = new() { ["USD"] = 0.15m } }]
            });
        var viewModel = CreateViewModel(rates.Object);
        viewModel.SetParameter(new CurrencyPairParameter(new CurrencyPair("CNY", "USD")));

        await viewModel.LoadCommand.ExecuteAsync(null);

        Assert.Empty(viewModel.ChartPoints);
        Assert.Contains("数据不足", viewModel.StatusText);
        Assert.Empty(viewModel.RangeText);

        viewModel.SetParameter(new CurrencyPairParameter(new CurrencyPair("EUR", "JPY")));

        Assert.Equal("EUR / JPY", viewModel.PairText);
        Assert.Equal("—", viewModel.CurrentRateText);
        Assert.Empty(viewModel.SummaryText);
        Assert.Empty(viewModel.DataInfo);
    }

    [Fact]
    public async Task SaveRemoveAndOpenConverter_UseTheSelectedPair()
    {
        var pair = new CurrencyPair("CNY", "USD");
        var storage = new Mock<ISavedPairStorage>();
        storage.Setup(p => p.AddAsync(pair, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        storage.Setup(p => p.DeleteAsync(pair, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        object? navigationParameter = null;
        var navigation = new Mock<IMenuNavigationService>();
        navigation.Setup(p => p.NavigateTo(MenuNavigationConstant.ConverterView,
                It.IsAny<object?>()))
            .Callback<string, object?>((_, value) => navigationParameter = value);
        var viewModel = CreateViewModel(Mock.Of<IExchangeRateService>(),
            storage.Object, navigation.Object);
        viewModel.SetParameter(new CurrencyPairParameter(pair));

        await viewModel.SavePairCommand.ExecuteAsync(null);
        Assert.Equal("已加入常用货币对", viewModel.SaveStatus);
        await viewModel.RemoveSavedPairCommand.ExecuteAsync(null);
        Assert.Equal("已从常用货币对移除", viewModel.SaveStatus);
        viewModel.OpenConverterCommand.Execute(null);

        Assert.Equal(pair, Assert.IsType<CurrencyPairParameter>(navigationParameter).Pair);
        storage.Verify(p => p.AddAsync(pair, It.IsAny<CancellationToken>()), Times.Once);
        storage.Verify(p => p.DeleteAsync(pair, It.IsAny<CancellationToken>()), Times.Once);
    }

    private static CurrencyDetailViewModel CreateViewModel(
        IExchangeRateService rates,
        ISavedPairStorage? savedPairs = null,
        IMenuNavigationService? navigation = null)
    {
        var clock = new Mock<IDateTimeProvider>();
        clock.SetupGet(p => p.Today).Returns(Today);
        return new CurrencyDetailViewModel(rates, new TrendAnalysisService(),
            savedPairs ?? Mock.Of<ISavedPairStorage>(),
            navigation ?? Mock.Of<IMenuNavigationService>(), clock.Object);
    }
}
