using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using ExchangeRateLite.Library.Helpers;
using ExchangeRateLite.Library.Models;
using ExchangeRateLite.Library.Services;

namespace ExchangeRateLite.Library.ViewModels;

public sealed class RateBoardViewModel : ViewModelBase
{
    private readonly ICurrencyCatalogService _catalog;
    private readonly IExchangeRateService _rateService;
    private readonly ICurrencyStrengthService _strengthService;
    private readonly ISavedPairStorage _savedPairStorage;
    private readonly IPreferenceStorage _preferenceStorage;
    private readonly IContentNavigationService _contentNavigationService;
    private readonly IMenuNavigationService _menuNavigationService;
    private readonly IDateTimeProvider _clock;
    private Currency? _selectedBaseCurrency;
    private string _dataInfo = string.Empty;
    private bool _initialized;
    private bool _hasStrengthData;

    public RateBoardViewModel(
        ICurrencyCatalogService catalog,
        IExchangeRateService rateService,
        ICurrencyStrengthService strengthService,
        ISavedPairStorage savedPairStorage,
        IPreferenceStorage preferenceStorage,
        IContentNavigationService contentNavigationService,
        IMenuNavigationService menuNavigationService,
        IDateTimeProvider clock)
    {
        _catalog = catalog;
        _rateService = rateService;
        _strengthService = strengthService;
        _savedPairStorage = savedPairStorage;
        _preferenceStorage = preferenceStorage;
        _contentNavigationService = contentNavigationService;
        _menuNavigationService = menuNavigationService;
        _clock = clock;

        LoadCommand = new AsyncRelayCommand(() => _initialized ? LoadAsync(false) : InitializeAsync());
        RefreshCommand = new AsyncRelayCommand(() => LoadAsync(true));
        BaseChangedCommand = new AsyncRelayCommand(() => LoadAsync(false));
        ShowDetailCommand = new RelayCommand<RateBoardRow>(ShowDetail);
        UseConverterCommand = new RelayCommand<RateBoardRow>(UseConverter);
        SavePairCommand = new AsyncRelayCommand<RateBoardRow>(SavePairAsync);
        OpenReverseSearchCommand = new RelayCommand(OpenReverseSearch);
        OpenComparisonCommand = new AsyncRelayCommand(OpenComparisonAsync);
        RetryCommand = new AsyncRelayCommand(RetryAsync);
    }

    public ObservableCollection<Currency> Currencies { get; } = [];

    public ObservableCollection<RateBoardRow> RateRows { get; } = [];

    public ObservableCollection<StrengthRow> TopGains { get; } = [];

    public ObservableCollection<StrengthRow> TopLosses { get; } = [];

    public override string HeaderTitle => "汇率看板";

    public Currency? SelectedBaseCurrency
    {
        get => _selectedBaseCurrency;
        set
        {
            if (SetProperty(ref _selectedBaseCurrency, value))
            {
                RateRows.Clear();
                ClearStrengthRows();
                DataInfo = string.Empty;
                StatusText = string.Empty;
                ClearError();
                OnPropertyChanged(nameof(IsEmpty));
            }
        }
    }

    public bool IsEmpty => RateRows.Count == 0;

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

    public bool HasStrengthData
    {
        get => _hasStrengthData;
        private set => SetProperty(ref _hasStrengthData, value);
    }

    public IAsyncRelayCommand LoadCommand { get; }

    public IAsyncRelayCommand RefreshCommand { get; }

    public IAsyncRelayCommand BaseChangedCommand { get; }

    public IRelayCommand<RateBoardRow> ShowDetailCommand { get; }

    public IRelayCommand<RateBoardRow> UseConverterCommand { get; }

    public IAsyncRelayCommand<RateBoardRow> SavePairCommand { get; }

    public IRelayCommand OpenReverseSearchCommand { get; }

    public IAsyncRelayCommand OpenComparisonCommand { get; }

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

            _selectedBaseCurrency = Currencies.FirstOrDefault(p => p.Code == "CNY")
                                    ?? Currencies.FirstOrDefault();
            OnPropertyChanged(nameof(SelectedBaseCurrency));
            _initialized = true;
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

        if (_initialized)
        {
            await LoadAsync(false);
        }
    }

    public async Task LoadAsync(bool forceRefresh)
    {
        if (SelectedBaseCurrency is null || IsBusy)
        {
            return;
        }

        IsBusy = true;
        var operation = BeginOperation();
        var baseCode = SelectedBaseCurrency.Code;
        var latestDataInfo = string.Empty;
        ClearError();
        StatusText = "正在加载汇率看板";
        try
        {
            var latest = await _rateService.GetLatestAsync(
                baseCode,
                forceRefresh,
                operation.Token);
            operation.Token.ThrowIfCancellationRequested();
            var savedPairs = await _savedPairStorage.GetAllAsync(operation.Token);
            operation.Token.ThrowIfCancellationRequested();
            if (SelectedBaseCurrency?.Code != baseCode)
            {
                return;
            }
            var savedOrder = savedPairs
                .Where(p => p.BaseCurrency == baseCode)
                .Select((p, index) => (p.QuoteCurrency, index))
                .ToDictionary(p => p.QuoteCurrency, p => p.index, StringComparer.OrdinalIgnoreCase);

            var rows = Currencies
                .Where(p => !string.Equals(p.Code, baseCode, StringComparison.OrdinalIgnoreCase))
                .Select(currency => new
                {
                    Currency = currency,
                    Rank = savedOrder.TryGetValue(currency.Code, out var index)
                        ? index
                        : int.MaxValue
                })
                .OrderBy(p => p.Rank)
                .ThenBy(p => p.Currency.Code)
                .Select(p => new RateBoardRow
                {
                    Currency = p.Currency,
                    Rate = latest.GetRate(p.Currency.Code),
                    RateText = FormattingHelper.FormatRate(latest.GetRate(p.Currency.Code)),
                    DataDateText = FormattingHelper.FormatDate(
                        latest.GetRateDate(p.Currency.Code))
                })
                .Where(p => p.Rate > 0)
                .ToList();

            RateRows.Clear();
            foreach (var row in rows)
            {
                RateRows.Add(row);
            }
            OnPropertyChanged(nameof(IsEmpty));

            ClearStrengthRows();
            latestDataInfo =
                $"基准 {baseCode} · 汇率 {DataStatus(latest.IsFromCache, latest.IsStale)} · 来源 Frankfurter" +
                (latest.RefreshFailed ? " · 汇率刷新失败，已回退缓存" : string.Empty);
            DataInfo = $"{latestDataInfo} · 正在加载涨跌榜";
            var rangeStart = _clock.Today.AddDays(-6);
            var range = await _rateService.GetRangeAsync(
                baseCode,
                rangeStart,
                _clock.Today,
                forceRefresh,
                operation.Token,
                quoteCurrencies: Currencies.Select(p => p.Code).ToList());
            operation.Token.ThrowIfCancellationRequested();
            if (SelectedBaseCurrency?.Code != baseCode)
            {
                return;
            }

            var ranked = _strengthService.Rank(range, Currencies.ToList());
            foreach (var entry in ranked.Where(p => p.ChangePercent > 0).Take(5))
            {
                TopGains.Add(ToStrengthRow(entry));
            }

            foreach (var entry in ranked.Where(p => p.ChangePercent < 0)
                         .OrderBy(p => p.ChangePercent)
                         .Take(5))
            {
                TopLosses.Add(ToStrengthRow(entry));
            }

            HasStrengthData = TopGains.Count > 0 || TopLosses.Count > 0;
            var refreshFailed = latest.RefreshFailed || range.RefreshFailed;
            DataInfo =
                $"{latestDataInfo} · 涨跌 {DataStatus(range.IsFromCache, range.IsStale)}" +
                (range.RefreshFailed ? " · 涨跌榜刷新失败，已回退缓存" : string.Empty);
            StatusText = refreshFailed && forceRefresh
                ? "手动刷新失败，已显示本地缓存"
                : $"已加载 {RateRows.Count} 个币种";
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            if (SelectedBaseCurrency?.Code == baseCode)
            {
                if (latestDataInfo.Length > 0)
                {
                    DataInfo = $"{latestDataInfo} · 涨跌榜暂不可用";
                    StatusText = $"已加载 {RateRows.Count} 个币种";
                    ErrorMessage = $"加载涨跌榜失败：{ex.Message}";
                }
                else
                {
                    StatusText = "汇率刷新失败";
                    ErrorMessage = $"加载汇率看板失败：{ex.Message}";
                }
            }
        }
        finally
        {
            IsBusy = false;
            await CompleteOperationAsync(operation);
        }
    }

    public void ShowDetail(RateBoardRow? row)
    {
        if (row is null || SelectedBaseCurrency is null)
        {
            return;
        }

        _contentNavigationService.NavigateTo(
            ContentNavigationConstant.CurrencyDetailView,
            new CurrencyPairParameter(
                new CurrencyPair(SelectedBaseCurrency.Code, row.Currency.Code)));
    }

    public void UseConverter(RateBoardRow? row)
    {
        if (row is null || SelectedBaseCurrency is null)
        {
            return;
        }

        _menuNavigationService.NavigateTo(
            MenuNavigationConstant.ConverterView,
            new CurrencyPairParameter(
                new CurrencyPair(SelectedBaseCurrency.Code, row.Currency.Code)));
    }

    public async Task SavePairAsync(RateBoardRow? row)
    {
        if (row is null || SelectedBaseCurrency is null)
        {
            return;
        }

        try
        {
            var added = await _savedPairStorage.AddAsync(
                new CurrencyPair(SelectedBaseCurrency.Code, row.Currency.Code));
            StatusText = added
                ? $"{row.Currency.Code} 已加入常用货币对"
                : $"{row.Currency.Code} 已在常用货币对中";
        }
        catch (Exception ex)
        {
            ErrorMessage = $"保存常用货币对失败：{ex.Message}";
        }
    }

    public void OpenReverseSearch() =>
        _menuNavigationService.NavigateTo(
            MenuNavigationConstant.ReverseSearchView,
            new ReverseSearchParameter
            {
                BaseCurrency = SelectedBaseCurrency?.Code ?? "CNY",
                BaseAmount = 1m,
                TargetAmount = 100m
            });

    private async Task OpenComparisonAsync()
    {
        if (SelectedBaseCurrency is null || RateRows.Count < 2)
        {
            StatusText = "至少需要两个可用币种才能生成对比。";
            return;
        }

        AppPreferences preferences;
        try
        {
            preferences = await _preferenceStorage.GetPreferencesAsync();
        }
        catch (Exception ex)
        {
            StatusText = $"读取默认币种失败：{ex.Message}";
            return;
        }

        var available = RateRows
            .Select(p => p.Currency.Code)
            .Where(p => !string.Equals(
                p,
                SelectedBaseCurrency.Code,
                StringComparison.OrdinalIgnoreCase))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var targets = new[]
            {
                preferences.DefaultQuoteCurrency,
                "USD",
                "EUR",
                "JPY",
                "GBP"
            }
            .Where(p => available.Contains(p))
            .Concat(RateRows.Select(p => p.Currency.Code))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(2)
            .ToList();
        if (targets.Count < 2)
        {
            StatusText = "至少需要两个可用币种才能生成对比。";
            return;
        }

        _contentNavigationService.NavigateTo(
            ContentNavigationConstant.ComparisonView,
            new ComparisonParameter
            {
                BaseCurrency = SelectedBaseCurrency.Code,
                QuoteCurrencies = targets,
                PeriodDays = 30
            });
    }

    private async Task RetryAsync()
    {
        if (!_initialized || Currencies.Count == 0)
        {
            await InitializeAsync();
            return;
        }

        await LoadAsync(true);
    }

    private static StrengthRow ToStrengthRow(StrengthEntry entry) => new()
    {
        Entry = entry,
        ChangeText = FormattingHelper.FormatPercent(entry.ChangePercent),
        RateText = FormattingHelper.FormatRate(entry.CurrentRate),
        DateText =
            $"{FormattingHelper.FormatDate(entry.PreviousDate)} → {FormattingHelper.FormatDate(entry.CurrentDate)}"
    };

    private void ClearStrengthRows()
    {
        TopGains.Clear();
        TopLosses.Clear();
        HasStrengthData = false;
    }

    private static string DataStatus(bool cached, bool stale) =>
        stale ? "过期缓存" : cached ? "本地缓存" : "在线数据";
}
