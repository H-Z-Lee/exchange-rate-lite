using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using ExchangeRateLite.Library.Helpers;
using ExchangeRateLite.Library.Models;
using ExchangeRateLite.Library.Services;

namespace ExchangeRateLite.Library.ViewModels;

public sealed class ReverseSearchViewModel : ViewModelBase
{
    private readonly ICurrencyCatalogService _catalog;
    private readonly IExchangeRateService _rateService;
    private readonly IReverseRateSearchService _searchService;
    private readonly IContentNavigationService _contentNavigationService;
    private readonly IMenuNavigationService _menuNavigationService;
    private readonly IPreferenceStorage _preferenceStorage;
    private Currency? _selectedBaseCurrency;
    private string _baseAmountText = "1";
    private string _targetAmountText = "100";
    private ToleranceOption _selectedTolerance;
    private string _noExactMessage = string.Empty;
    private string _dataInfo = string.Empty;
    private int _decimalPlaces = 2;
    private bool _initialized;
    private ReverseSearchParameter? _pendingParameter;
    private string _parameterError = string.Empty;

    public ReverseSearchViewModel(
        ICurrencyCatalogService catalog,
        IExchangeRateService rateService,
        IReverseRateSearchService searchService,
        IContentNavigationService contentNavigationService,
        IMenuNavigationService menuNavigationService,
        IPreferenceStorage preferenceStorage)
    {
        _catalog = catalog;
        _rateService = rateService;
        _searchService = searchService;
        _contentNavigationService = contentNavigationService;
        _menuNavigationService = menuNavigationService;
        _preferenceStorage = preferenceStorage;
        ToleranceOptions =
        [
            new ToleranceOption { Value = 0.1m, Label = "0.1%" },
            new ToleranceOption { Value = 1m, Label = "1%" },
            new ToleranceOption { Value = 5m, Label = "5%" }
        ];
        _selectedTolerance = ToleranceOptions[1];
        LoadCommand = new AsyncRelayCommand(InitializeAsync);
        SearchCommand = new AsyncRelayCommand(SearchAsync);
        OpenDetailCommand = new RelayCommand<ReverseSearchResultRow>(OpenDetail);
        UseConverterCommand = new RelayCommand<ReverseSearchResultRow>(UseConverter);
        RetryCommand = new AsyncRelayCommand(RetryAsync);
    }

    public ObservableCollection<Currency> Currencies { get; } = [];

    public ObservableCollection<ReverseSearchResultRow> Hits { get; } = [];

    public ObservableCollection<ReverseSearchResultRow> AboveTarget { get; } = [];

    public ObservableCollection<ReverseSearchResultRow> BelowTarget { get; } = [];

    public override string HeaderTitle => "汇率侦探";

    public IReadOnlyList<ToleranceOption> ToleranceOptions { get; }

    public Currency? SelectedBaseCurrency
    {
        get => _selectedBaseCurrency;
        set
        {
            if (SetProperty(ref _selectedBaseCurrency, value))
            {
                ClearResults();
            }
        }
    }

    public string BaseAmountText
    {
        get => _baseAmountText;
        set
        {
            if (SetProperty(ref _baseAmountText, value))
            {
                ClearResults();
            }
        }
    }

    public string TargetAmountText
    {
        get => _targetAmountText;
        set
        {
            if (SetProperty(ref _targetAmountText, value))
            {
                ClearResults();
            }
        }
    }

    public ToleranceOption SelectedTolerance
    {
        get => _selectedTolerance;
        set
        {
            if (SetProperty(ref _selectedTolerance, value))
            {
                ClearResults();
            }
        }
    }

    public string NoExactMessage
    {
        get => _noExactMessage;
        private set => SetProperty(ref _noExactMessage, value);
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

    public bool HasHits => Hits.Count > 0;

    public bool HasAboveTarget => AboveTarget.Count > 0;

    public bool HasBelowTarget => BelowTarget.Count > 0;

    public IAsyncRelayCommand LoadCommand { get; }

    public IAsyncRelayCommand SearchCommand { get; }

    public IRelayCommand<ReverseSearchResultRow> OpenDetailCommand { get; }

    public IRelayCommand<ReverseSearchResultRow> UseConverterCommand { get; }

    public IAsyncRelayCommand RetryCommand { get; }

    public override void SetParameter(object? parameter)
    {
        CancelPendingOperations();
        if (parameter is not ReverseSearchParameter reverseSearchParameter)
        {
            _pendingParameter = null;
            _parameterError = "收到无效的反查参数。";
            ClearResults();
            ErrorMessage = _parameterError;
            return;
        }

        _parameterError = string.Empty;
        _pendingParameter = reverseSearchParameter;
        ClearResults();
        ApplyPendingParameter();
    }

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

            SelectedBaseCurrency = Currencies.FirstOrDefault(p => p.Code == "CNY")
                                   ?? Currencies.FirstOrDefault();
            var preferences = await _preferenceStorage.GetPreferencesAsync(
                operation.Token);
            operation.Token.ThrowIfCancellationRequested();
            _decimalPlaces = preferences.DecimalPlaces is >= 0 and <= 8
                ? preferences.DecimalPlaces
                : 2;
            _initialized = true;
            ApplyPendingParameter();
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

    public async Task SearchAsync()
    {
        if (IsBusy)
        {
            return;
        }

        if (SelectedBaseCurrency is null)
        {
            ClearResults();
            ErrorMessage = "请选择基准币种。";
            return;
        }

        if (Currencies.Count == 0)
        {
            ClearResults();
            ErrorMessage = "币种目录尚未加载，请稍后重试。";
            return;
        }

        if (!FormattingHelper.TryParseAmount(BaseAmountText, out var baseAmount) ||
            baseAmount <= 0)
        {
            ClearResults();
            ErrorMessage = "基准金额必须大于零。";
            return;
        }

        if (!FormattingHelper.TryParseAmount(TargetAmountText, out var targetAmount) ||
            targetAmount <= 0)
        {
            ClearResults();
            ErrorMessage = "目标数值必须大于零。";
            return;
        }

        var baseCode = SelectedBaseCurrency.Code;
        var baseAmountText = BaseAmountText;
        var targetAmountText = TargetAmountText;
        var tolerance = SelectedTolerance;
        IsBusy = true;
        var operation = BeginOperation();
        ClearError();
        ClearResults();
        try
        {
            var snapshot = await _rateService.GetLatestAsync(
                baseCode,
                cancellationToken: operation.Token);
            operation.Token.ThrowIfCancellationRequested();
            if (!string.Equals(
                    SelectedBaseCurrency?.Code,
                    baseCode,
                    StringComparison.OrdinalIgnoreCase) ||
                BaseAmountText != baseAmountText ||
                TargetAmountText != targetAmountText ||
                !ReferenceEquals(SelectedTolerance, tolerance))
            {
                StatusText = "输入已改变，请重新寻找。";
                return;
            }

            var matches = _searchService.Search(
                snapshot,
                Currencies.ToList(),
                baseAmount,
                targetAmount,
                tolerance.Value);
            var allHits = matches.Where(p => p.IsHit).ToList();
            var hits = allHits.Take(8).ToList();
            var above = matches
                .Where(p => !p.IsHit && p.Direction > 0)
                .Take(3)
                .ToList();
            var below = matches
                .Where(p => !p.IsHit && p.Direction < 0)
                .Take(3)
                .ToList();
            foreach (var item in hits)
            {
                Hits.Add(ToRow(item));
            }

            foreach (var item in above)
            {
                AboveTarget.Add(ToRow(item));
            }

            foreach (var item in below)
            {
                BelowTarget.Add(ToRow(item));
            }

            OnPropertyChanged(nameof(HasHits));
            OnPropertyChanged(nameof(HasAboveTarget));
            OnPropertyChanged(nameof(HasBelowTarget));
            var hasCandidates = HasAboveTarget || HasBelowTarget;
            NoExactMessage = Hits.Count == 0
                ? hasCandidates
                    ? $"在 ±{tolerance.Label} 范围内没有命中币种，以下为最接近的候选。"
                    : "当前没有可用的反查候选。"
                : $"在 ±{tolerance.Label} 范围内共找到 {allHits.Count} 个命中" +
                  (allHits.Count > hits.Count
                      ? $"，当前显示误差最小的 {hits.Count} 个。"
                      : "。");
            StatusText =
                $"{FormattingHelper.FormatAmount(baseAmount, null, _decimalPlaces)} {baseCode} 的目标值为 {FormattingHelper.FormatAmount(targetAmount, null, _decimalPlaces)}，按相对误差排序";
            DataInfo =
                "各币种采用其最新可用日期 · " +
                $"{(snapshot.IsStale ? "过期缓存" : snapshot.IsFromCache ? "本地缓存" : "在线数据")} · 来源 Frankfurter" +
                (snapshot.RefreshFailed ? " · 刷新失败，已回退缓存" : string.Empty);
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"反查失败：{ex.Message}";
        }
        finally
        {
            IsBusy = false;
            await CompleteOperationAsync(operation);
        }
    }

    public void OpenDetail(ReverseSearchResultRow? row)
    {
        if (row is null || SelectedBaseCurrency is null)
        {
            return;
        }

        _contentNavigationService.NavigateTo(
            ContentNavigationConstant.CurrencyDetailView,
            new CurrencyPairParameter(
                new CurrencyPair(SelectedBaseCurrency.Code, row.Match.Currency.Code)));
    }

    public void UseConverter(ReverseSearchResultRow? row)
    {
        if (row is null || SelectedBaseCurrency is null ||
            !FormattingHelper.TryParseAmount(BaseAmountText, out var amount))
        {
            return;
        }

        _menuNavigationService.NavigateTo(
            MenuNavigationConstant.ConverterView,
            new CurrencyPairParameter(
                new CurrencyPair(SelectedBaseCurrency.Code, row.Match.Currency.Code),
                amount));
    }

    private void ApplyPendingParameter()
    {
        if (_pendingParameter is null || Currencies.Count == 0)
        {
            return;
        }

        SelectedBaseCurrency =
            Currencies.FirstOrDefault(p =>
                string.Equals(
                    p.Code,
                    _pendingParameter.BaseCurrency,
                    StringComparison.OrdinalIgnoreCase))
            ?? Currencies.FirstOrDefault(p => p.Code == "CNY")
            ?? Currencies.FirstOrDefault();
        BaseAmountText = FormattingHelper.FormatInputAmount(
            _pendingParameter.BaseAmount);
        TargetAmountText = FormattingHelper.FormatInputAmount(
            _pendingParameter.TargetAmount);
        _pendingParameter = null;
    }

    private ReverseSearchResultRow ToRow(ReverseSearchMatch match) => new()
    {
        Match = match,
        ActualText =
            $"{FormattingHelper.FormatAmount(match.ActualAmount, match.Currency, _decimalPlaces)} {match.Currency.Code}",
        ErrorText = $"相对误差 {FormattingHelper.FormatPercent(match.RelativeError * 100m).TrimStart('+')}",
        DifferenceText =
            $"{(match.Difference >= 0 ? "高" : "低")}出 {FormattingHelper.FormatAmount(Math.Abs(match.Difference), match.Currency, _decimalPlaces)}",
        DirectionText = match.Direction switch
        {
            > 0 => "高于目标",
            < 0 => "低于目标",
            _ => "等于目标"
        },
        BadgeText = match.IsHit ? "命中" : match.Direction > 0 ? "上方最近" : "下方最近",
        DataDateText =
            $"数据日期 {FormattingHelper.FormatDate(match.DataDate)}"
    };

    private void ClearResults()
    {
        Hits.Clear();
        AboveTarget.Clear();
        BelowTarget.Clear();
        NoExactMessage = string.Empty;
        DataInfo = string.Empty;
        StatusText = string.Empty;
        ClearError();
        OnPropertyChanged(nameof(HasHits));
        OnPropertyChanged(nameof(HasAboveTarget));
        OnPropertyChanged(nameof(HasBelowTarget));
    }

    private async Task RetryAsync()
    {
        if (!string.IsNullOrWhiteSpace(_parameterError))
        {
            ErrorMessage = _parameterError;
            return;
        }

        if (!_initialized || Currencies.Count == 0)
        {
            await InitializeAsync();
            return;
        }

        await SearchAsync();
    }
}
