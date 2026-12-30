using ExchangeRateLite.Library.Services;
using ExchangeRateLite.Library.ViewModels;

namespace ExchangeRateLite.Library.Services;

public sealed class MenuNavigationService : IMenuNavigationService
{
    private readonly IViewModelProvider _viewModelProvider;

    public MenuNavigationService(IViewModelProvider viewModelProvider)
    {
        _viewModelProvider = viewModelProvider;
    }

    public void NavigateTo(string view, object? parameter = null)
    {
        var page = _viewModelProvider.GetPage(view);
        if (parameter is not null)
        {
            page.SetParameter(parameter);
        }

        _viewModelProvider.GetRequired<MainViewModel>()
            .SetMenuAndContent(view, page);
    }
}
