using ExchangeRateLite.Library.Models;
using ExchangeRateLite.Library.Services;
using ExchangeRateLite.Library.ViewModels;
using Moq;

namespace ExchangeRateLite.UnitTest.ViewModels;

public sealed class UserDataActionsTest
{
    [Fact]
    public async Task History_DeleteRequiresConfirmationAndRefreshesVisibleRecords()
    {
        var records = new List<ConversionRecord>
        {
            new() { Id = 1, BaseCurrency = "CNY", QuoteCurrency = "USD", Amount = 100, Result = 15 },
            new() { Id = 2, BaseCurrency = "CNY", QuoteCurrency = "EUR", Amount = 100, Result = 14 }
        };
        var storage = new Mock<IConversionHistoryStorage>();
        storage.Setup(p => p.GetRecentAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => records.ToList());
        storage.Setup(p => p.DeleteAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .Callback<int, CancellationToken>((id, _) => records.RemoveAll(p => p.Id == id))
            .Returns(Task.CompletedTask);
        var preferences = new Mock<IPreferenceStorage>();
        preferences.Setup(p => p.GetPreferencesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AppPreferences());
        var alert = new Mock<IAlertService>();
        alert.Setup(p => p.ConfirmAsync(It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(false);
        var viewModel = new HistoryViewModel(storage.Object, preferences.Object,
            Mock.Of<IMenuNavigationService>(), alert.Object);
        await viewModel.LoadCommand.ExecuteAsync(null);

        await viewModel.DeleteCommand.ExecuteAsync(viewModel.Records[0]);
        Assert.Equal(2, viewModel.Records.Count);
        storage.Verify(p => p.DeleteAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);

        alert.Setup(p => p.ConfirmAsync(It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(true);
        await viewModel.DeleteCommand.ExecuteAsync(viewModel.Records[0]);
        Assert.Equal(2, Assert.Single(viewModel.Records).Record.Id);
        Assert.False(viewModel.HasError);
    }

    [Fact]
    public async Task History_ClearRequiresConfirmationAndRemovesAllRecords()
    {
        var records = new List<ConversionRecord>
        {
            new() { Id = 1, BaseCurrency = "CNY", QuoteCurrency = "USD", Amount = 100 }
        };
        var storage = new Mock<IConversionHistoryStorage>();
        storage.Setup(p => p.GetRecentAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => records.ToList());
        storage.Setup(p => p.ClearAsync(It.IsAny<CancellationToken>()))
            .Callback(records.Clear)
            .Returns(Task.CompletedTask);
        var preferences = new Mock<IPreferenceStorage>();
        preferences.Setup(p => p.GetPreferencesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AppPreferences());
        var alert = new Mock<IAlertService>();
        alert.Setup(p => p.ConfirmAsync(It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(false);
        var viewModel = new HistoryViewModel(storage.Object, preferences.Object,
            Mock.Of<IMenuNavigationService>(), alert.Object);
        await viewModel.LoadCommand.ExecuteAsync(null);

        await viewModel.ClearCommand.ExecuteAsync(null);
        Assert.Single(viewModel.Records);
        storage.Verify(p => p.ClearAsync(It.IsAny<CancellationToken>()), Times.Never);

        alert.Setup(p => p.ConfirmAsync(It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(true);
        await viewModel.ClearCommand.ExecuteAsync(null);
        Assert.True(viewModel.IsEmpty);
        Assert.Equal("暂无换算历史", viewModel.StatusText);
    }

    [Fact]
    public async Task Settings_ClearCommandsRequireConfirmationAndAffectOnlySelectedData()
    {
        var cache = new Mock<IRateCacheStorage>();
        var history = new Mock<IConversionHistoryStorage>();
        var cart = new Mock<ICurrencyCartService>();
        var alert = new Mock<IAlertService>();
        alert.Setup(p => p.ConfirmAsync(It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(false);
        var viewModel = new SettingsViewModel(
            Mock.Of<ICurrencyCatalogService>(), Mock.Of<IPreferenceStorage>(),
            cache.Object, history.Object, cart.Object,
            Mock.Of<IConnectivityService>(), alert.Object);

        await viewModel.ClearCacheCommand.ExecuteAsync(null);
        await viewModel.ClearHistoryCommand.ExecuteAsync(null);
        await viewModel.ClearCartCommand.ExecuteAsync(null);
        cache.Verify(p => p.ClearAsync(It.IsAny<CancellationToken>()), Times.Never);
        history.Verify(p => p.ClearAsync(It.IsAny<CancellationToken>()), Times.Never);
        cart.Verify(p => p.ClearAsync(It.IsAny<CancellationToken>()), Times.Never);

        alert.Setup(p => p.ConfirmAsync(It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(true);
        await viewModel.ClearCacheCommand.ExecuteAsync(null);
        cache.Verify(p => p.ClearAsync(It.IsAny<CancellationToken>()), Times.Once);
        history.Verify(p => p.ClearAsync(It.IsAny<CancellationToken>()), Times.Never);
        cart.Verify(p => p.ClearAsync(It.IsAny<CancellationToken>()), Times.Never);
        Assert.Equal("汇率缓存已清理", viewModel.StatusText);

        await viewModel.ClearHistoryCommand.ExecuteAsync(null);
        await viewModel.ClearCartCommand.ExecuteAsync(null);
        history.Verify(p => p.ClearAsync(It.IsAny<CancellationToken>()), Times.Once);
        cart.Verify(p => p.ClearAsync(It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal("购物车已清理", viewModel.StatusText);
    }
}
