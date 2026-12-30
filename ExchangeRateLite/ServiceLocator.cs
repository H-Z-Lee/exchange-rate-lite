using ExchangeRateLite.Library.Helpers;
using ExchangeRateLite.Library.Services;
using ExchangeRateLite.Library.ViewModels;
using ExchangeRateLite.Services;
using Microsoft.Extensions.DependencyInjection;

namespace ExchangeRateLite;

public sealed class ServiceLocator
{
    private readonly IServiceProvider _serviceProvider;

    public ServiceLocator()
    {
        var services = new ServiceCollection();
        var httpClient = new HttpClient
        {
            BaseAddress = new Uri(AppConstants.FrankfurterBaseUrl),
            Timeout = AppConstants.HttpTimeout
        };

        services.AddSingleton(httpClient);
        services.AddSingleton<IFinancialDataClient, FrankfurterClient>();
        services.AddSingleton<IAppPathProvider, AppPathProvider>();
        services.AddSingleton<IAppLogger, FileAppLogger>();
        services.AddSingleton<ILocalDatabase, LocalDatabase>();
        services.AddSingleton<IDateTimeProvider, DateTimeProvider>();
        services.AddSingleton<IConnectivityService, ConnectivityService>();
        services.AddSingleton<IPreferenceStorage, FilePreferenceStorage>();
        services.AddSingleton<IRateCacheStorage, RateCacheStorage>();
        services.AddSingleton<ICurrencyMetadataStorage, CurrencyMetadataStorage>();
        services.AddSingleton<ICurrencyCatalogService, CurrencyCatalogService>();
        services.AddSingleton<IExchangeRateService, ExchangeRateService>();
        services.AddSingleton<IConversionService, ConversionService>();
        services.AddSingleton<ITrendAnalysisService, TrendAnalysisService>();
        services.AddSingleton<IReverseRateSearchService, ReverseRateSearchService>();
        services.AddSingleton<ICurrencyStrengthService, CurrencyStrengthService>();
        services.AddSingleton<ICurrencyCartService, CurrencyCartService>();
        services.AddSingleton<ISavedPairStorage, SavedPairStorage>();
        services.AddSingleton<IConversionHistoryStorage, ConversionHistoryStorage>();
        services.AddSingleton<IUserDataMigrationService, UserDataMigrationService>();
        services.AddSingleton<IApplicationInitializationService, ApplicationInitializationService>();
        services.AddSingleton<IAlertService, AlertService>();
        services.AddSingleton<IClipboardService, ClipboardService>();

        services.AddSingleton<IViewModelProvider>(provider =>
            new ViewModelProvider(provider));
        services.AddSingleton<IRootNavigationService, RootNavigationService>();
        services.AddSingleton<IMenuNavigationService, MenuNavigationService>();
        services.AddSingleton<IContentNavigationService, ContentNavigationService>();

        services.AddSingleton<MainWindowViewModel>();
        services.AddSingleton<MainViewModel>();
        services.AddTransient<InitializationViewModel>();
        services.AddTransient<ConverterViewModel>();
        services.AddTransient<RateBoardViewModel>();
        services.AddTransient<CurrencyDetailViewModel>();
        services.AddTransient<ComparisonViewModel>();
        services.AddTransient<ReverseSearchViewModel>();
        services.AddTransient<MultiCurrencyCartViewModel>();
        services.AddTransient<WatchlistViewModel>();
        services.AddTransient<HistoryViewModel>();
        services.AddTransient<SettingsViewModel>();

        _serviceProvider = services.BuildServiceProvider(
            new ServiceProviderOptions
            {
                ValidateOnBuild = true,
                ValidateScopes = true
            });
    }

    public MainWindowViewModel MainWindowViewModel =>
        _serviceProvider.GetRequiredService<MainWindowViewModel>();

    public IAppLogger Logger =>
        _serviceProvider.GetRequiredService<IAppLogger>();
}
