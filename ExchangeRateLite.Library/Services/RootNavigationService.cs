using ExchangeRateLite.Library.Services;
using ExchangeRateLite.Library.ViewModels;

namespace ExchangeRateLite.Library.Services;

public sealed class RootNavigationService : IRootNavigationService
{
    private readonly IViewModelProvider _viewModelProvider;

    public RootNavigationService(IViewModelProvider viewModelProvider)
    {
        _viewModelProvider = viewModelProvider;
    }

    public void NavigateTo(string view)
    {
        var page = _viewModelProvider.GetPage(view);
        _viewModelProvider.GetRequired<MainWindowViewModel>().Content = page;
    }
}
