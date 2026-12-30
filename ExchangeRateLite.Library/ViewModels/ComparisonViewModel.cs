using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using ExchangeRateLite.Library.Helpers;
using ExchangeRateLite.Library.Models;
using ExchangeRateLite.Library.Services;

namespace ExchangeRateLite.Library.ViewModels;

public sealed class ComparisonViewModel : ViewModelBase
{
    private readonly ICurrencyCatalogService _catalog;
    private readonly IExchangeRateService _rateService;
    private readonly ITrendAnalysisService _trendAnalysisService;
    private readonly IDateTimeProvider _clock;
    private Currency? _selectedBaseCurrency;
    private Currency? _target1;
    private Currency? _target2;
    private Currency? _target3;
    private int _selectedPeriodDays = 30;
    private IReadOnlyList<ComparisonSeries> _series = [];
    private string _dataInfo = string.Empty;
    private bool _initialized;
    private ComparisonParameter? _pendingParameter;
    private string _parameterError = string.Empty;

    public ComparisonViewModel(
        ICurrencyCatalogService catalog,
        IExchangeRateService rateService,
        ITrendAnalysisService trendAnalysisService,
        IDateTimeProvider clock)
    {
        _catalog = catalog;
        _rateService = rateService;
        _trendAnalysisService = trendAnalysisService;
        _clock = clock;
        Periods = [7, 30, 90];
        LoadCommand = new AsyncRelayCommand(InitializeAsync);
        CompareCommand = new AsyncRelayCommand(CompareAsync);
        ChangePeriodCommand = new AsyncRelayCommand<string>(ChangePeriodTextAsync);
        RetryCommand = new AsyncRelayCommand(RetryAsync);
    }

    public ObservableCollection<Currency> Currencies { get; } = [];

    public ObservableCollection<ComparisonSummaryRow> SummaryRows { get; } = [];

    public IReadOnlyList<int> Periods { get; }

    public override string HeaderTitle => "多币种对比";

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

    public Currency? Target1
    {
        get => _target1;
        set
        {
            if (SetProperty(ref _target1, value))
            {
                ClearResults();
            }
        }
    }

    public Currency? Target2
    {
        get => _target2;
        set
        {
            if (SetProperty(ref _target2, value))
            {
                ClearResults();
            }
        }
    }

    public Currency? Target3
    {
        get => _target3;
        set
        {
            if (SetProperty(ref _target3, value))
            {
                ClearResults();
            }
        }
    }

    public int SelectedPeriodDays
    {
        get => _selectedPeriodDays;
        private set
        {
            if (SetProperty(ref _selectedPeriodDays, value))
            {
                ClearResults();
                OnPropertyChanged(nameof(Is7Days));
                OnPropertyChanged(nameof(Is30Days));
                OnPropertyChanged(nameof(Is90Days));
            }
        }
    }

    public bool Is7Days => SelectedPeriodDays == 7;

    public bool Is30Days => SelectedPeriodDays == 30;

    public bool Is90Days => SelectedPeriodDays == 90;

    public IReadOnlyList<ComparisonSeries> Series
    {
        get => _series;
        private set => SetProperty(ref _series, value);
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

    public bool HasComparison => Series.Count > 0;

    public IAsyncRelayCommand LoadCommand { get; }

    public IAsyncRelayCommand CompareCommand { get; }

    public IAsyncRelayCommand<string> ChangePeriodCommand { get; }

    public IAsyncRelayCommand RetryCommand { get; }

    public override void SetParameter(object? parameter)
    {
        CancelPendingOperations();
        if (parameter is not ComparisonParameter comparisonParameter)
        {
            _pendingParameter = null;
            _parameterError = "收到无效的多币种对比参数。";
            ClearResults();
            ErrorMessage = _parameterError;
            return;
        }

        _parameterError = string.Empty;
        _pendingParameter = comparisonParameter;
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

            _initialized = true;
            SelectedBaseCurrency = FindCurrency("CNY") ?? Currencies.FirstOrDefault();
            Target1 = FindCurrency("USD");
            Target2 = FindCurrency("EUR");
            Target3 = FindCurrency("JPY");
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

        if (_initialized && string.IsNullOrWhiteSpace(_parameterError))
        {
            await CompareAsync();
        }
    }

    public async Task CompareAsync()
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

        var targets = new[] { Target1, Target2, Target3 }
            .Where(p => p is not null)
            .Select(p => p!)
            .Where(p => !string.Equals(
                p.Code,
                SelectedBaseCurrency.Code,
                StringComparison.OrdinalIgnoreCase))
            .GroupBy(p => p.Code, StringComparer.OrdinalIgnoreCase)
            .Select(p => p.First())
            .ToList();

        if (targets.Count < 2)
        {
            ClearResults();
            ErrorMessage = "请选择至少两个不同的目标币种。";
            return;
        }

        IsBusy = true;
        var operation = BeginOperation();
        ClearError();
        try
        {
            var baseCode = SelectedBaseCurrency.Code;
            var periodDays = SelectedPeriodDays;
            var targetCodes = targets.Select(p => p.Code).ToList();
            var start = _clock.Today.AddDays(-(periodDays - 1));
            var range = await _rateService.GetRangeAsync(
                baseCode,
                start,
                _clock.Today,
                cancellationToken: operation.Token,
                quoteCurrencies: targetCodes);
            operation.Token.ThrowIfCancellationRequested();
            if (!string.Equals(
                    SelectedBaseCurrency?.Code,
                    baseCode,
                    StringComparison.OrdinalIgnoreCase) ||
                SelectedPeriodDays != periodDays ||
                !CurrentTargetCodes().SequenceEqual(
                    targetCodes,
                    StringComparer.OrdinalIgnoreCase))
            {
                StatusText = "选择已改变，请重新生成对比。";
                return;
            }

            var series = targetCodes
                .Select(p => _trendAnalysisService.BuildComparisonSeries(range, p))
                .Where(p => p.Points.Count >= 2)
                .ToList();
            Series = series;
            SummaryRows.Clear();
            if (series.Count < 2)
            {
                Series = [];
                DataInfo = string.Empty;
                StatusText = "至少需要两个包含两个以上数据点的币种。";
                OnPropertyChanged(nameof(HasComparison));
                return;
            }

            foreach (var item in series)
            {
                var high = item.Points.MaxBy(p => p.Value)!;
                var low = item.Points.MinBy(p => p.Value)!;
                SummaryRows.Add(new ComparisonSummaryRow
                {
                    CurrencyCode = item.QuoteCurrency,
                    ChangeText = FormattingHelper.FormatPercent(item.ChangePercent),
                    HighText = $"最高 {high.Value:N2}",
                    LowText = $"最低 {low.Value:N2}",
                    IsPositive = item.ChangePercent >= 0
                });
            }

            var latestDate = series
                .SelectMany(p => p.Points)
                .Select(p => p.Date)
                .DefaultIfEmpty(_clock.Today)
                .Max();
            DataInfo =
                $"基准 {baseCode} · {periodDays} 天 · 最新 {FormattingHelper.FormatDate(latestDate)} · {DataStatus(range.IsFromCache, range.IsStale)} · 来源 Frankfurter" +
                (range.RefreshFailed ? " · 刷新失败，已回退缓存" : string.Empty);
            StatusText = series.Count < targetCodes.Count
                ? "部分币种数据不足，已从对比中移除。"
                : "对比已更新";
            OnPropertyChanged(nameof(HasComparison));
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            ClearResults();
            ErrorMessage = $"查询走势失败：{ex.Message}";
        }
        finally
        {
            IsBusy = false;
            await CompleteOperationAsync(operation);
        }
    }

    public async Task ChangePeriodAsync(int days)
    {
        if (days is not (7 or 30 or 90))
        {
            return;
        }

        SelectedPeriodDays = days;
        await CompareAsync();
    }

    public Task ChangePeriodTextAsync(string? value) =>
        int.TryParse(value, out var days)
            ? ChangePeriodAsync(days)
            : Task.CompletedTask;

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

        await CompareAsync();
    }

    private void ApplyPendingParameter()
    {
        if (_pendingParameter is null || Currencies.Count == 0)
        {
            return;
        }

        SelectedBaseCurrency = FindCurrency(_pendingParameter.BaseCurrency);
        var targets = _pendingParameter.QuoteCurrencies
            .Select(FindCurrency)
            .Where(p => p is not null)
            .Select(p => p!)
            .ToArray();
        Target1 = targets.ElementAtOrDefault(0);
        Target2 = targets.ElementAtOrDefault(1);
        Target3 = targets.ElementAtOrDefault(2);
        SelectedPeriodDays = _pendingParameter.PeriodDays is 7 or 30 or 90
            ? _pendingParameter.PeriodDays
            : 30;
        _pendingParameter = null;
    }

    private Currency? FindCurrency(string? code) =>
        string.IsNullOrWhiteSpace(code)
            ? null
            : Currencies.FirstOrDefault(
                p => string.Equals(p.Code, code, StringComparison.OrdinalIgnoreCase));

    private IReadOnlyList<string> CurrentTargetCodes() =>
        new[] { Target1, Target2, Target3 }
            .Where(p => p is not null)
            .Select(p => p!.Code)
            .Where(p => !string.Equals(
                p,
                SelectedBaseCurrency?.Code,
                StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    private void ClearResults()
    {
        Series = [];
        SummaryRows.Clear();
        DataInfo = string.Empty;
        StatusText = string.Empty;
        ClearError();
        OnPropertyChanged(nameof(HasComparison));
    }

    private static string DataStatus(bool cached, bool stale) =>
        stale ? "过期缓存" : cached ? "本地缓存" : "在线数据";
}
