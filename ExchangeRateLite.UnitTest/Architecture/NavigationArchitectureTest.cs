using ExchangeRateLite.Library.Models;
using ExchangeRateLite.Library.Services;
using ExchangeRateLite.Library.ViewModels;
using Moq;

namespace ExchangeRateLite.UnitTest.Architecture;

public class NavigationArchitectureTest
{
    [Fact]
    public void MenuNavigation_InjectsParameterAndReplacesMenuContent()
    {
        var main = new MainViewModel(new Mock<IMenuNavigationService>().Object);
        var page = new ParameterProbeViewModel("转换");
        var provider = new TestViewModelProvider(main, page);
        var navigation = new MenuNavigationService(provider);
        var parameter = new CurrencyPairParameter(
            new CurrencyPair("USD", "EUR"),
            25m);

        navigation.NavigateTo(MenuNavigationConstant.ConverterView, parameter);

        Assert.Same(parameter, page.LastParameter);
        Assert.Same(page, main.Content);
        Assert.Single(main.ContentStack);
        Assert.Equal(
            MenuNavigationConstant.ConverterView,
            main.SelectedMenuItem?.View);
    }

    [Fact]
    public void ContentNavigation_InjectsParameterAndPushesStack()
    {
        var main = new MainViewModel(new Mock<IMenuNavigationService>().Object);
        var menuPage = new ParameterProbeViewModel("汇率看板");
        main.SetMenuAndContent(MenuNavigationConstant.RateBoardView, menuPage);
        var detailPage = new ParameterProbeViewModel("货币详情");
        var provider = new TestViewModelProvider(main, detailPage);
        var navigation = new ContentNavigationService(provider);
        var parameter = new CurrencyPairParameter(
            new CurrencyPair("CNY", "USD"));

        navigation.NavigateTo(ContentNavigationConstant.CurrencyDetailView, parameter);

        Assert.Same(parameter, detailPage.LastParameter);
        Assert.Same(detailPage, main.Content);
        Assert.Equal(2, main.ContentStack.Count);
        Assert.True(main.CanGoBack);
        Assert.Equal("货币详情", main.Title);

        main.GoBack();

        Assert.Equal("汇率看板", main.Title);
    }

    [Fact]
    public void RootNavigation_ReplacesRootContent()
    {
        var root = new MainWindowViewModel(
            new Mock<IRootNavigationService>().Object);
        var page = new ParameterProbeViewModel("根页面");
        var provider = new TestViewModelProvider(
            new MainViewModel(new Mock<IMenuNavigationService>().Object),
            page,
            root);
        var navigation = new RootNavigationService(provider);

        navigation.NavigateTo(RootNavigationConstant.MainView);

        Assert.Same(page, root.Content);
    }

    private sealed class ParameterProbeViewModel : ViewModelBase
    {
        private readonly string _title;

        public ParameterProbeViewModel(string title)
        {
            _title = title;
        }

        public override string HeaderTitle => _title;

        public object? LastParameter { get; private set; }

        public override void SetParameter(object? parameter)
        {
            LastParameter = parameter;
        }
    }

    private sealed class TestViewModelProvider : IViewModelProvider
    {
        private readonly MainViewModel _mainViewModel;
        private readonly ViewModelBase _page;
        private readonly MainWindowViewModel? _mainWindowViewModel;

        public TestViewModelProvider(
            MainViewModel mainViewModel,
            ViewModelBase page,
            MainWindowViewModel? mainWindowViewModel = null)
        {
            _mainViewModel = mainViewModel;
            _page = page;
            _mainWindowViewModel = mainWindowViewModel;
        }

        public ViewModelBase GetPage(string view) => _page;

        public T GetRequired<T>() where T : ViewModelBase
        {
            if (typeof(T) == typeof(MainWindowViewModel))
            {
                return (T)(object)(_mainWindowViewModel
                    ?? throw new InvalidOperationException(
                        "Main window view model was not configured."));
            }

            return (T)(object)_mainViewModel;
        }
    }
}
