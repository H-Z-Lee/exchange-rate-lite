using ExchangeRateLite.Library.ViewModels;

namespace ExchangeRateLite.Library.Services;

public interface IViewModelProvider
{
    ViewModelBase GetPage(string view);

    T GetRequired<T>() where T : ViewModelBase;
}
