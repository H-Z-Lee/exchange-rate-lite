using CommunityToolkit.Mvvm.Input;
using ExchangeRateLite.Library.Helpers;
using ExchangeRateLite.Library.Models;
using ExchangeRateLite.Library.Services;

namespace ExchangeRateLite.Library.ViewModels;

public sealed class CurrencyDetailViewModel : ViewModelBase
{
    private readonly IExchangeRateService _rateService;
    private readonly ITrendAnalysisService _trendAnalysisService;
    private readonly ISavedPairStorage _savedPairStorage;
    private readonly IMenuNavigationService _menuNavigationService;
    private readonly IDateTimeProvider _clock;
    private CurrencyPair? _pair;
    private int _selectedPeriodDays = 30;
    private IReadOnlyList<RatePoint> _chartPoints = [];
    private string _currentRateText = "—";
    private string _conversionExampleText = string.Empty;
    private string _dataInfo = string.Empty;
    private string _summaryText = string.Empty;
    private string _rangeText = string.Empty;
    private string _saveStatus = string.Empty;
    private bool _saveStatusIsSuccess = true;

    public CurrencyDetailViewModel(
        IExchangeRateService rateService,
        ITrendAnalysisService trendAnalysisService,
        ISavedPairStorage savedPairStorage,
        IMenuNavigationService menuNavigationService,
        IDateTimeProvider clock)
    {
        _rateService = rateService;
        _trendAnalysisService = trendAnalysisService;
        _savedPairStorage = savedPairStorage;
        _menuNavigationService = menuNavigationService;
        _clock = clock;

        LoadCommand = new AsyncRelayCommand(LoadAsync);
        ChangePeriodCommand = new AsyncRelayCommand<string>(ChangePeriodTextAsync);
        SavePairCommand = new AsyncRelayCommand(SavePairAsync);
        RemoveSavedPairCommand = new AsyncRelayCommand(RemoveSavedPairAsync);
        OpenConverterCommand = new RelayCommand(OpenConverter);
        RetryCommand = new AsyncRelayCommand(LoadAsync);
        Periods = [7, 30, 90];
    }

    public IReadOnlyList<int> Periods { get; }

    public int SelectedPeriodDays
    {
        get => _selectedPeriodDays;
        private set
        {
            if (SetProperty(ref _selectedPeriodDays, value))
            {
                OnPropertyChanged(nameof(Is7Days));
                OnPropertyChanged(nameof(Is30Days));
                OnPropertyChanged(nameof(Is90Days));
            }
        }
    }

    public bool Is7Days => SelectedPeriodDays == 7;

    public bool Is30Days => SelectedPeriodDays == 30;

    public bool Is90Days => SelectedPeriodDays == 90;

    public IReadOnlyList<RatePoint> ChartPoints
    {
        get => _chartPoints;
        private set => SetProperty(ref _chartPoints, value);
    }

    public string PairText => _pair is null ? "尚未选择货币对" : _pair.Value.ToString();

    public override string HeaderTitle => PairText;

    public string CurrentRateText
    {
        get => _currentRateText;
        private set => SetProperty(ref _currentRateText, value);
    }

    public string ConversionExampleText
    {
        get => _conversionExampleText;
        private set => SetProperty(ref _conversionExampleText, value);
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

    public string SummaryText
    {
        get => _summaryText;
        private set => SetProperty(ref _summaryText, value);
    }

    public string RangeText
    {
        get => _rangeText;
        private set => SetProperty(ref _rangeText, value);
    }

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

    public IAsyncRelayCommand<string> ChangePeriodCommand { get; }

    public IAsyncRelayCommand SavePairCommand { get; }

    public IAsyncRelayCommand RemoveSavedPairCommand { get; }

    public IRelayCommand OpenConverterCommand { get; }

    public IAsyncRelayCommand RetryCommand { get; }

    public override void SetParameter(object? parameter)
    {
        CancelPendingOperations();
        _pair = parameter is CurrencyPairParameter pairParameter
            ? pairParameter.Pair
            : null;
        ClearContent();
        OnPropertyChanged(nameof(PairText));
    }

    public async Task LoadAsync()
    {
        if (IsBusy || _pair is null)
        {
            if (_pair is null)
            {
                ErrorMessage = "没有收到有效的货币对参数。";
            }

            return;
        }

        IsBusy = true;
        var operation = BeginOperation();
        ClearError();
        try
        {
            var pair = _pair.Value;
            var periodDays = SelectedPeriodDays;
            var start = _clock.Today.AddDays(-(periodDays - 1));
            var range = await _rateService.GetRangeAsync(
                pair.BaseCurrency,
                start,
                _clock.Today,
                cancellationToken: operation.Token,
                quoteCurrencies: [pair.QuoteCurrency]);
            operation.Token.ThrowIfCancellationRequested();
            if (_pair != pair || SelectedPeriodDays != periodDays)
            {
                StatusText = "货币对或周期已改变，请重新加载走势。";
                return;
            }

            var series = _trendAnalysisService.BuildSeries(range, pair.QuoteCurrency);
            ChartPoints = series.Points.Count >= 2 ? series.Points : [];
            var latestPoint = series.Points.LastOrDefault();
            CurrentRateText = latestPoint is null
                ? "—"
                : $"1 {pair.BaseCurrency} ≈ {FormattingHelper.FormatRate(latestPoint.Value)} {pair.QuoteCurrency}";
            ConversionExampleText = latestPoint is null
                ? string.Empty
                : $"100 {pair.BaseCurrency} ≈ {FormattingHelper.FormatRate(100m * latestPoint.Value)} {pair.QuoteCurrency}";
            DataInfo =
                latestPoint is null
                    ? $"周期 {periodDays} 天 · {DataStatus(series.IsFromCache, series.IsStale)} · 来源 Frankfurter"
                    : $"周期 {periodDays} 天 · 最新 {FormattingHelper.FormatDate(latestPoint.Date)} · {DataStatus(series.IsFromCache, series.IsStale)} · 来源 Frankfurter" +
                      (series.RefreshFailed ? " · 刷新失败，已回退缓存" : string.Empty);

            var summary = _trendAnalysisService.Summarize(series);
            if (summary is null)
            {
                SummaryText = "所选周期没有可用汇率。";
                RangeText = string.Empty;
            }
            else
            {
                SummaryText =
                    $"期初 {FormattingHelper.FormatRate(summary.First)} → 期末 {FormattingHelper.FormatRate(summary.Last)} · " +
                    $"区间变化 {FormattingHelper.FormatPercent(summary.ChangePercent)} · 平均 {FormattingHelper.FormatRate(summary.Average)}";
                RangeText =
                    $"最高 {FormattingHelper.FormatRate(summary.High)} ({FormattingHelper.FormatDate(summary.HighDate!.Value)})　" +
                    $"最低 {FormattingHelper.FormatRate(summary.Low)} ({FormattingHelper.FormatDate(summary.LowDate!.Value)})";
            }

            StatusText = series.Points.Count < 2
                ? "数据不足：少于两个有效数据点"
                : "走势已更新";
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            ClearContent();
            ErrorMessage = $"加载走势失败：{ex.Message}";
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
        await LoadAsync();
    }

    public Task ChangePeriodTextAsync(string? value) =>
        int.TryParse(value, out var days)
            ? ChangePeriodAsync(days)
            : Task.CompletedTask;

    public async Task SavePairAsync()
    {
        if (_pair is null)
        {
            return;
        }

        try
        {
            var added = await _savedPairStorage.AddAsync(_pair.Value);
            SetSaveStatus(
                added ? "已加入常用货币对" : "该货币对已在常用列表中",
                true);
        }
        catch (Exception ex)
        {
            SetSaveStatus($"保存失败：{ex.Message}", false);
        }
    }

    public async Task RemoveSavedPairAsync()
    {
        if (_pair is null)
        {
            return;
        }

        try
        {
            var removed = await _savedPairStorage.DeleteAsync(_pair.Value);
            SetSaveStatus(
                removed
                    ? "已从常用货币对移除"
                    : "该货币对不在常用列表中",
                true);
        }
        catch (Exception ex)
        {
            SetSaveStatus($"移除失败：{ex.Message}", false);
        }
    }

    public void OpenConverter()
    {
        if (_pair is null)
        {
            return;
        }

        _menuNavigationService.NavigateTo(
            MenuNavigationConstant.ConverterView,
            new CurrencyPairParameter(_pair.Value));
    }

    private void ClearContent()
    {
        ChartPoints = [];
        CurrentRateText = "—";
        ConversionExampleText = string.Empty;
        DataInfo = string.Empty;
        SummaryText = string.Empty;
        RangeText = string.Empty;
        SetSaveStatus(string.Empty, true);
    }

    private void SetSaveStatus(string message, bool isSuccess)
    {
        SaveStatus = message;
        SaveStatusIsSuccess = isSuccess;
    }

    private static string DataStatus(bool cached, bool stale) =>
        stale ? "过期缓存" : cached ? "本地缓存" : "在线数据";
}
