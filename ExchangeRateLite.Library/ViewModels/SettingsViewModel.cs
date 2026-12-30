using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using ExchangeRateLite.Library.Helpers;
using ExchangeRateLite.Library.Models;
using ExchangeRateLite.Library.Services;

namespace ExchangeRateLite.Library.ViewModels;

public sealed class SettingsViewModel : ViewModelBase
{
    private readonly ICurrencyCatalogService _catalog;
    private readonly IPreferenceStorage _preferenceStorage;
    private readonly IRateCacheStorage _rateCacheStorage;
    private readonly IConversionHistoryStorage _historyStorage;
    private readonly ICurrencyCartService _cartService;
    private readonly IConnectivityService _connectivityService;
    private readonly IAlertService _alertService;
    private Currency? _defaultBaseCurrency;
    private Currency? _defaultQuoteCurrency;
    private int _decimalPlaces = 2;
    private int _cacheCount;
    private bool _initialized;
    private string _networkText = "网络状态未知";

    public SettingsViewModel(
        ICurrencyCatalogService catalog,
        IPreferenceStorage preferenceStorage,
        IRateCacheStorage rateCacheStorage,
        IConversionHistoryStorage historyStorage,
        ICurrencyCartService cartService,
        IConnectivityService connectivityService,
        IAlertService alertService)
    {
        _catalog = catalog;
        _preferenceStorage = preferenceStorage;
        _rateCacheStorage = rateCacheStorage;
        _historyStorage = historyStorage;
        _cartService = cartService;
        _connectivityService = connectivityService;
        _alertService = alertService;
        DecimalPlacesOptions = [0, 2, 3, 4, 6, 8];
        LoadCommand = new AsyncRelayCommand(InitializeAsync);
        SaveCommand = new AsyncRelayCommand(SaveAsync);
        ClearCacheCommand = new AsyncRelayCommand(ClearCacheAsync);
        ClearHistoryCommand = new AsyncRelayCommand(ClearHistoryAsync);
        ClearCartCommand = new AsyncRelayCommand(ClearCartAsync);
        RefreshStatusCommand = new AsyncRelayCommand(RefreshStatusAsync);
        RefreshCatalogCommand = new AsyncRelayCommand(RefreshCatalogAsync);
        RetryCommand = new AsyncRelayCommand(RetryAsync);
    }

    public ObservableCollection<Currency> Currencies { get; } = [];

    public IReadOnlyList<int> DecimalPlacesOptions { get; }

    public override string HeaderTitle => "设置";

    public Currency? DefaultBaseCurrency
    {
        get => _defaultBaseCurrency;
        set => SetProperty(ref _defaultBaseCurrency, value);
    }

    public Currency? DefaultQuoteCurrency
    {
        get => _defaultQuoteCurrency;
        set => SetProperty(ref _defaultQuoteCurrency, value);
    }

    public int DecimalPlaces
    {
        get => _decimalPlaces;
        set => SetProperty(ref _decimalPlaces, value);
    }

    public int CacheCount
    {
        get => _cacheCount;
        private set => SetProperty(ref _cacheCount, value);
    }

    public string VersionText =>
        $"Exchange Rate Lite · v{typeof(SettingsViewModel).Assembly.GetName().Version?.ToString(3) ?? "1.0.0"}";

    public string NetworkText
    {
        get => _networkText;
        private set => SetProperty(ref _networkText, value);
    }

    public string SourceText =>
        "汇率来自 Frankfurter v2 的公开参考数据接口，聚合多个数据提供者，不同币种的最新日期可能不同。该数据用于查询和估算，不代表银行成交价或投资建议。历史记录、常用货币对和购物车保存在本机；应用不收集账户或支付信息。来源：https://frankfurter.dev/";

    public IAsyncRelayCommand LoadCommand { get; }

    public IAsyncRelayCommand SaveCommand { get; }

    public IAsyncRelayCommand ClearCacheCommand { get; }

    public IAsyncRelayCommand ClearHistoryCommand { get; }

    public IAsyncRelayCommand ClearCartCommand { get; }

    public IAsyncRelayCommand RefreshStatusCommand { get; }

    public IAsyncRelayCommand RefreshCatalogCommand { get; }

    public IAsyncRelayCommand RetryCommand { get; }

    public async Task InitializeAsync()
    {
        if (_initialized || IsBusy)
        {
            return;
        }

        IsBusy = true;
        var operation = BeginOperation();
        try
        {
            var currencies = await _catalog.GetCurrenciesAsync(
                cancellationToken: operation.Token);
            operation.Token.ThrowIfCancellationRequested();
            Currencies.Clear();
            foreach (var currency in currencies)
            {
                Currencies.Add(currency);
            }

            var preferences = await _preferenceStorage.GetPreferencesAsync(
                operation.Token);
            operation.Token.ThrowIfCancellationRequested();
            DefaultBaseCurrency = FindCurrency(preferences.DefaultBaseCurrency)
                                  ?? Currencies.FirstOrDefault();
            DefaultQuoteCurrency = FindCurrency(preferences.DefaultQuoteCurrency)
                                   ?? Currencies.FirstOrDefault();
            DecimalPlaces = preferences.DecimalPlaces is >= 0 and <= 8
                ? preferences.DecimalPlaces
                : 2;
            CacheCount = await _rateCacheStorage.CountAsync(operation.Token);
            await UpdateNetworkTextAsync(operation.Token);
            _initialized = true;
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"加载设置失败：{ex.Message}";
        }
        finally
        {
            IsBusy = false;
            await CompleteOperationAsync(operation);
        }
    }

    public async Task SaveAsync()
    {
        if (IsBusy)
        {
            return;
        }

        if (DefaultBaseCurrency is null || DefaultQuoteCurrency is null)
        {
            ErrorMessage = "请选择默认货币对。";
            return;
        }

        IsBusy = true;
        var operation = BeginOperation();
        try
        {
            var preferences = await _preferenceStorage.GetPreferencesAsync(
                operation.Token);
            operation.Token.ThrowIfCancellationRequested();
            preferences.DefaultBaseCurrency = DefaultBaseCurrency.Code;
            preferences.DefaultQuoteCurrency = DefaultQuoteCurrency.Code;
            preferences.DecimalPlaces = DecimalPlaces;
            await _preferenceStorage.SavePreferencesAsync(
                preferences,
                operation.Token);
            operation.Token.ThrowIfCancellationRequested();
            StatusText = "设置已保存";
            ClearError();
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"保存设置失败：{ex.Message}";
        }
        finally
        {
            IsBusy = false;
            await CompleteOperationAsync(operation);
        }
    }

    public async Task ClearCacheAsync()
    {
        if (IsBusy)
        {
            return;
        }

        var confirmed = await _alertService.ConfirmAsync(
            "清理汇率缓存",
            "清理后，下次查询需要重新访问网络。确定继续吗？");
        if (!confirmed)
        {
            return;
        }

        IsBusy = true;
        var operation = BeginOperation();
        try
        {
            await _rateCacheStorage.ClearAsync(operation.Token);
            CacheCount = 0;
            StatusText = "汇率缓存已清理";
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"清理汇率缓存失败：{ex.Message}";
        }
        finally
        {
            IsBusy = false;
            await CompleteOperationAsync(operation);
        }
    }

    public async Task RefreshStatusAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        var operation = BeginOperation();
        try
        {
            CacheCount = await _rateCacheStorage.CountAsync(operation.Token);
            await UpdateNetworkTextAsync(operation.Token);
            StatusText = "本地状态已刷新";
            ClearError();
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"刷新本地状态失败：{ex.Message}";
        }
        finally
        {
            IsBusy = false;
            await CompleteOperationAsync(operation);
        }
    }

    public async Task RefreshCatalogAsync()
    {
        if (IsBusy)
        {
            return;
        }

        var baseCode = DefaultBaseCurrency?.Code;
        var quoteCode = DefaultQuoteCurrency?.Code;
        IsBusy = true;
        var operation = BeginOperation();
        try
        {
            var refreshResult = await _catalog.RefreshAsync(operation.Token);
            operation.Token.ThrowIfCancellationRequested();
            var currencies = refreshResult.Currencies;
            Currencies.Clear();
            foreach (var currency in currencies)
            {
                Currencies.Add(currency);
            }

            DefaultBaseCurrency =
                FindCurrency(baseCode ?? string.Empty)
                ?? Currencies.FirstOrDefault(p => p.Code == "CNY")
                ?? Currencies.FirstOrDefault();
            DefaultQuoteCurrency =
                FindCurrency(quoteCode ?? string.Empty)
                ?? Currencies.FirstOrDefault(p => p.Code == "USD")
                ?? Currencies.FirstOrDefault();
            StatusText = refreshResult.RefreshFailed
                ? $"刷新失败，已显示本地币种目录，共 {Currencies.Count} 种法币。"
                : $"币种目录已刷新，共 {Currencies.Count} 种法币";
            ClearError();
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"刷新币种目录失败：{ex.Message}";
        }
        finally
        {
            IsBusy = false;
            await CompleteOperationAsync(operation);
        }
    }

    public async Task ClearHistoryAsync()
    {
        if (IsBusy)
        {
            return;
        }

        var confirmed = await _alertService.ConfirmAsync(
            "清理换算历史",
            "确定清空全部换算历史吗？");
        if (!confirmed)
        {
            return;
        }

        IsBusy = true;
        var operation = BeginOperation();
        try
        {
            await _historyStorage.ClearAsync(operation.Token);
            StatusText = "换算历史已清理";
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"清理换算历史失败：{ex.Message}";
        }
        finally
        {
            IsBusy = false;
            await CompleteOperationAsync(operation);
        }
    }

    public async Task ClearCartAsync()
    {
        if (IsBusy)
        {
            return;
        }

        var confirmed = await _alertService.ConfirmAsync(
            "清理购物车",
            "确定清空多币种购物车吗？");
        if (!confirmed)
        {
            return;
        }

        IsBusy = true;
        var operation = BeginOperation();
        try
        {
            await _cartService.ClearAsync(operation.Token);
            StatusText = "购物车已清理";
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"清理购物车失败：{ex.Message}";
        }
        finally
        {
            IsBusy = false;
            await CompleteOperationAsync(operation);
        }
    }

    private Currency? FindCurrency(string code) =>
        Currencies.FirstOrDefault(
            p => string.Equals(p.Code, code, StringComparison.OrdinalIgnoreCase));

    private async Task UpdateNetworkTextAsync(
        CancellationToken cancellationToken)
    {
        NetworkText = await _connectivityService.IsNetworkAvailableAsync(
            cancellationToken)
            ? "网络可用"
            : "当前无法连接数据源";
    }

    private async Task RetryAsync()
    {
        if (!_initialized || Currencies.Count == 0)
        {
            await InitializeAsync();
            return;
        }

        await RefreshStatusAsync();
    }
}
