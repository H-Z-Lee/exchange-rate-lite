using ExchangeRateLite.Library.Services;
using ExchangeRateLite.Library.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace ExchangeRateLite.Services;

public sealed class ViewModelProvider : IViewModelProvider
{
    private readonly IServiceProvider _serviceProvider;

    public ViewModelProvider(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    public ViewModelBase GetPage(string view) => view switch
    {
        RootNavigationConstant.InitializationView =>
            _serviceProvider.GetRequiredService<InitializationViewModel>(),
        RootNavigationConstant.MainView =>
            _serviceProvider.GetRequiredService<MainViewModel>(),
        MenuNavigationConstant.ConverterView =>
            _serviceProvider.GetRequiredService<ConverterViewModel>(),
        MenuNavigationConstant.RateBoardView =>
            _serviceProvider.GetRequiredService<RateBoardViewModel>(),
        MenuNavigationConstant.ReverseSearchView =>
            _serviceProvider.GetRequiredService<ReverseSearchViewModel>(),
        MenuNavigationConstant.ComparisonView or ContentNavigationConstant.ComparisonView =>
            _serviceProvider.GetRequiredService<ComparisonViewModel>(),
        MenuNavigationConstant.MultiCurrencyCartView =>
            _serviceProvider.GetRequiredService<MultiCurrencyCartViewModel>(),
        MenuNavigationConstant.WatchlistView =>
            _serviceProvider.GetRequiredService<WatchlistViewModel>(),
        MenuNavigationConstant.HistoryView =>
            _serviceProvider.GetRequiredService<HistoryViewModel>(),
        MenuNavigationConstant.SettingsView =>
            _serviceProvider.GetRequiredService<SettingsViewModel>(),
        ContentNavigationConstant.CurrencyDetailView =>
            _serviceProvider.GetRequiredService<CurrencyDetailViewModel>(),
        _ => throw new ArgumentException($"未知页面：{view}", nameof(view))
    };

    public T GetRequired<T>() where T : ViewModelBase =>
        _serviceProvider.GetRequiredService<T>();
}
