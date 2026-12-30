using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using ExchangeRateLite.Library.Helpers;
using ExchangeRateLite.Library.Models;
using ExchangeRateLite.Library.Services;

namespace ExchangeRateLite.Library.ViewModels;

public sealed class ConverterViewModel : ViewModelBase
{
    private readonly ICurrencyCatalogService _catalog;
    private readonly IExchangeRateService _rateService;
    private readonly IConversionService _conversionService;
    private readonly IConversionHistoryStorage _historyStorage;
    private readonly ISavedPairStorage _savedPairStorage;
    private readonly IPreferenceStorage _preferenceStorage;
    private readonly IClipboardService _clipboard;
    private readonly IContentNavigationService _contentNavigationService;
    private readonly IDateTimeProvider _clock;
    private Currency? _selectedBaseCurrency;
    private Currency? _selectedQuoteCurrency;
    private string _amountText = "100";
    private string _resultText = "—";
    private string _rateText = "选择币种后开始换算";
    private string _dataInfo = string.Empty;
    private string _saveStatus = string.Empty;
    private bool _saveStatusIsSuccess = true;
    private bool _initialized;
    private CurrencyPair? _pendingPair;
    private string _parameterError = string.Empty;
    private int _decimalPlaces = 2;

    public ConverterViewModel(
        ICurrencyCatalogService catalog,
        IExchangeRateService rateService,
        IConversionService conversionService,
        IConversionHistoryStorage historyStorage,
        ISavedPairStorage savedPairStorage,
        IPreferenceStorage preferenceStorage,
        IClipboardService clipboard,
        IContentNavigationService contentNavigationService,
        IDateTimeProvider clock)
    {
        _catalog = catalog;
        _rateService = rateService;
        _conversionService = conversionService;
        _historyStorage = historyStorage;
        _savedPairStorage = savedPairStorage;
        _preferenceStorage = preferenceStorage;
        _clipboard = clipboard;
        _contentNavigationService = contentNavigationService;
        _clock = clock;

        LoadCommand = new AsyncRelayCommand(ActivateAsync);
        ConvertCommand = new AsyncRelayCommand(ConvertAsync);
        SwapCommand = new RelayCommand(Swap);
        CopyResultCommand = new AsyncRelayCommand(CopyResultAsync);
        SavePairCommand = new AsyncRelayCommand(SavePairAsync);
        ShowDetailCommand = new RelayCommand(ShowDetail);
        UseSavedPairCommand = new AsyncRelayCommand<SavedCurrencyPair>(UseSavedPairAsync);
        RetryCommand = new AsyncRelayCommand(RetryAsync);
    }

    public ObservableCollection<Currency> Currencies { get; } = [];

    public ObservableCollection<SavedCurrencyPair> SavedPairs { get; } = [];

    public bool HasSavedPairs => SavedPairs.Count > 0;

    public string CurrencyCountText => $"{Currencies.Count} 种法币";

    public override string HeaderTitle => "汇率换算";

    public Currency? SelectedBaseCurrency
    {
        get => _selectedBaseCurrency;
        set
        {
            if (SetProperty(ref _selectedBaseCurrency, value))
            {
                ClearResult();
            }
        }
    }

    public Currency? SelectedQuoteCurrency
    {
        get => _selectedQuoteCurrency;
        set
        {
            if (SetProperty(ref _selectedQuoteCurrency, value))
            {
                ClearResult();
            }
        }
    }

    public string AmountText
    {
        get => _amountText;
        set
        {
            if (SetProperty(ref _amountText, value))
            {
                ClearResult();
            }
        }
    }

    public string ResultText
    {
        get => _resultText;
        private set => SetProperty(ref _resultText, value);
    }

    public string RateText
    {
        get => _rateText;
        private set => SetProperty(ref _rateText, value);
    }

    public string DataInfo
    {
        get => _dataInfo;
        private set
        {
            if (SetProperty(ref _dataInfo, value))
            {
                OnPropertyChanged(nameof(HeaderDataInfo));
            }
        }
    }

    public override string HeaderDataInfo => DataInfo;

    public string SaveStatus
    {
        get => _saveStatus;
        private set => SetProperty(ref _saveStatus, value);
    }

    public bool SaveStatusIsSuccess
    {
        get => _saveStatusIsSuccess;
        private set => SetProperty(ref _saveStatusIsSuccess, value);
    }

    public IAsyncRelayCommand LoadCommand { get; }

    public IAsyncRelayCommand ConvertCommand { get; }

    public IRelayCommand SwapCommand { get; }

    public IAsyncRelayCommand CopyResultCommand { get; }

    public IAsyncRelayCommand SavePairCommand { get; }

    public IRelayCommand ShowDetailCommand { get; }

    public IAsyncRelayCommand<SavedCurrencyPair> UseSavedPairCommand { get; }

    public IAsyncRelayCommand RetryCommand { get; }

    public override void SetParameter(object? parameter)
    {
        CancelPendingOperations();
        if (parameter is not CurrencyPairParameter pairParameter)
        {
            _pendingPair = null;
            ClearResult();
            _parameterError = "收到无效的货币对参数。";
            ErrorMessage = _parameterError;
            return;
        }

        _parameterError = string.Empty;
        _pendingPair = pairParameter.Pair;
        if (pairParameter.Amount is > 0)
        {
            AmountText = FormattingHelper.FormatInputAmount(
                pairParameter.Amount.Value);
        }

        ApplyPendingPair();
    }

    public async Task InitializeAsync()
    {
        if (_initialized || IsBusy)
        {
            return;
        }

        IsBusy = true;
        var operation = BeginOperation();
        ClearError();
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

            await RefreshSavedPairsAsync(operation.Token);

            OnPropertyChanged(nameof(CurrencyCountText));
            var preferences = await _preferenceStorage.GetPreferencesAsync(
                operation.Token);
            operation.Token.ThrowIfCancellationRequested();
            _decimalPlaces = preferences.DecimalPlaces is >= 0 and <= 8
                ? preferences.DecimalPlaces
                : 2;
            SelectedBaseCurrency = FindCurrency(preferences.DefaultBaseCurrency)
                                   ?? Currencies.FirstOrDefault(p => p.Code == "CNY")
                                   ?? Currencies.FirstOrDefault();
            SelectedQuoteCurrency = FindCurrency(preferences.DefaultQuoteCurrency)
                                    ?? Currencies.FirstOrDefault(p => p.Code == "USD")
                                    ?? Currencies.FirstOrDefault();
            _initialized = true;
            ApplyPendingPair();
            if (!string.IsNullOrWhiteSpace(_parameterError))
            {
                ErrorMessage = _parameterError;
            }
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"加载币种失败：{ex.Message}";
        }
        finally
        {
            IsBusy = false;
            await CompleteOperationAsync(operation);
        }
    }

    public async Task ConvertAsync()
    {
        if (IsBusy)
        {
            return;
        }

        ClearError();
        SetSaveStatus(string.Empty, true);
        if (SelectedBaseCurrency is null || SelectedQuoteCurrency is null)
        {
            ErrorMessage = "请选择基准币种和目标币种。";
            return;
        }

        if (!FormattingHelper.TryParseAmount(AmountText, out var amount) || amount <= 0)
        {
            ErrorMessage = "请输入大于零的金额，不要使用千位分隔符。";
            return;
        }

        IsBusy = true;
        var operation = BeginOperation();
        try
        {
            var pair = new CurrencyPair(
                SelectedBaseCurrency.Code,
                SelectedQuoteCurrency.Code);
            var amountText = AmountText;
            var sameCurrency = pair.BaseCurrency == pair.QuoteCurrency;
            var snapshot = sameCurrency
                ? null
                : await _rateService.GetLatestAsync(
                    pair.BaseCurrency,
                    cancellationToken: operation.Token);
            operation.Token.ThrowIfCancellationRequested();
            if (SelectedBaseCurrency?.Code != pair.BaseCurrency ||
                SelectedQuoteCurrency?.Code != pair.QuoteCurrency ||
                AmountText != amountText)
            {
                StatusText = "输入已改变，请重新换算。";
                return;
            }

            var rate = snapshot?.GetRate(pair.QuoteCurrency) ?? 1m;
            if (rate <= 0)
            {
                throw new InvalidOperationException("当前数据中没有该币种汇率。");
            }

            var conversion = _conversionService.Convert(amount, rate);
            ResultText =
                $"{FormattingHelper.FormatAmount(conversion.Result, SelectedQuoteCurrency, _decimalPlaces)} {SelectedQuoteCurrency.Code}";
            RateText = sameCurrency
                ? $"1 {pair.BaseCurrency} = 1 {pair.QuoteCurrency}"
                : $"1 {pair.BaseCurrency} ≈ {FormattingHelper.FormatRate(rate)} {pair.QuoteCurrency}";
            DataInfo = snapshot is null
                ? "同币种换算 · 固定汇率 1"
                : $"数据日期 {FormattingHelper.FormatDate(snapshot.GetRateDate(pair.QuoteCurrency))} · " +
                $"{DataStatus(snapshot.IsFromCache, snapshot.IsStale)} · 来源 Frankfurter" +
                (snapshot.RefreshFailed ? " · 刷新失败，已回退缓存" : string.Empty);
            StatusText = "换算完成";

            var history = _conversionService.BuildHistoryRecord(
                pair,
                amount,
                rate,
                conversion.Result,
                _clock.Now);
            try
            {
                await _historyStorage.AddAsync(
                    history,
                    operation.Token);
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                SetSaveStatus(
                    $"结果已保留，但历史保存失败：{ex.Message}",
                    false);
            }
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            ClearResult();
            ErrorMessage = $"换算失败：{ex.Message}";
        }
        finally
        {
            IsBusy = false;
            await CompleteOperationAsync(operation);
        }
    }

    public void Swap()
    {
        (SelectedBaseCurrency, SelectedQuoteCurrency) =
            (SelectedQuoteCurrency, SelectedBaseCurrency);
        ClearResult();
    }

    public async Task CopyResultAsync()
    {
        if (string.IsNullOrWhiteSpace(ResultText) || ResultText == "—")
        {
            return;
        }

        try
        {
            var copied = await _clipboard.SetTextAsync(ResultText);
            SetSaveStatus(
                copied
                    ? "结果已复制"
                    : "当前环境无法访问剪贴板，请手动复制结果。",
                copied);
        }
        catch (Exception ex)
        {
            SetSaveStatus($"复制失败：{ex.Message}", false);
        }
    }

    public async Task SavePairAsync()
    {
        if (SelectedBaseCurrency is null || SelectedQuoteCurrency is null)
        {
            return;
        }

        if (string.Equals(
                SelectedBaseCurrency.Code,
                SelectedQuoteCurrency.Code,
                StringComparison.OrdinalIgnoreCase))
        {
            SetSaveStatus("基准币种和目标币种不能相同。", false);
            return;
        }

        try
        {
            var added = await _savedPairStorage.AddAsync(
                new CurrencyPair(
                    SelectedBaseCurrency.Code,
                    SelectedQuoteCurrency.Code));
            if (added)
            {
                await RefreshSavedPairsAsync();
            }

            SetSaveStatus(
                added ? "已加入常用货币对" : "该货币对已在常用列表中",
                true);
        }
        catch (Exception ex)
        {
            SetSaveStatus($"保存失败：{ex.Message}", false);
        }
    }

    public void ShowDetail()
    {
        if (SelectedBaseCurrency is null || SelectedQuoteCurrency is null)
        {
            ErrorMessage = "请先选择货币对。";
            return;
        }

        _contentNavigationService.NavigateTo(
            ContentNavigationConstant.CurrencyDetailView,
            new CurrencyPairParameter(
                new CurrencyPair(
                    SelectedBaseCurrency.Code,
                    SelectedQuoteCurrency.Code)));
    }

    public async Task UseSavedPairAsync(SavedCurrencyPair? pair)
    {
        if (pair is null || IsBusy)
        {
            return;
        }

        var baseCurrency = FindCurrency(pair.BaseCurrency);
        var quoteCurrency = FindCurrency(pair.QuoteCurrency);
        if (baseCurrency is null || quoteCurrency is null)
        {
            ErrorMessage = "该常用货币对包含当前目录中不存在的币种。";
            return;
        }

        SelectedBaseCurrency = baseCurrency;
        SelectedQuoteCurrency = quoteCurrency;
        await ConvertAsync();
    }

    private async Task RetryAsync()
    {
        if (!string.IsNullOrWhiteSpace(_parameterError))
        {
            ErrorMessage = _parameterError;
            return;
        }

        if (!_initialized)
        {
            await InitializeAsync();
            return;
        }

        await ConvertAsync();
    }

    private void ApplyPendingPair()
    {
        if (_pendingPair is null || Currencies.Count == 0)
        {
            return;
        }

        var pair = _pendingPair.Value;
        SelectedBaseCurrency = FindCurrency(pair.BaseCurrency);
        SelectedQuoteCurrency = FindCurrency(pair.QuoteCurrency);
        _pendingPair = null;
    }

    private Currency? FindCurrency(string code) =>
        Currencies.FirstOrDefault(
            p => string.Equals(p.Code, code, StringComparison.OrdinalIgnoreCase));

    private async Task RefreshSavedPairsAsync(
        CancellationToken cancellationToken = default)
    {
        var savedPairs = await _savedPairStorage.GetAllAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        SavedPairs.Clear();
        foreach (var pair in savedPairs)
        {
            SavedPairs.Add(pair);
        }
        OnPropertyChanged(nameof(HasSavedPairs));
    }

    private async Task ActivateAsync()
    {
        if (!_initialized)
        {
            await InitializeAsync();
            return;
        }

        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        var operation = BeginOperation();
        try
        {
            await RefreshSavedPairsAsync(operation.Token);
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"加载常用货币对失败：{ex.Message}";
        }
        finally
        {
            IsBusy = false;
            await CompleteOperationAsync(operation);
        }
    }

    private void ClearResult()
    {
        ResultText = "—";
        RateText = "选择币种后开始换算";
        DataInfo = string.Empty;
        SetSaveStatus(string.Empty, true);
    }

    private void SetSaveStatus(string message, bool isSuccess)
    {
        SaveStatus = message;
        SaveStatusIsSuccess = isSuccess;
    }

    private static string DataStatus(bool cached, bool stale) =>
        stale ? "已使用过期缓存" : cached ? "本地缓存" : "在线数据";
}
