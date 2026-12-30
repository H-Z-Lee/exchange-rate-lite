using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using ExchangeRateLite.Library.Helpers;
using ExchangeRateLite.Library.Models;
using ExchangeRateLite.Library.Services;

namespace ExchangeRateLite.Library.ViewModels;

public sealed class WatchlistViewModel : ViewModelBase
{
    private readonly ICurrencyCatalogService _catalog;
    private readonly IExchangeRateService _rateService;
    private readonly ISavedPairStorage _savedPairStorage;
    private readonly IContentNavigationService _contentNavigationService;
    private readonly IMenuNavigationService _menuNavigationService;
    private readonly IAlertService _alertService;
    private readonly SemaphoreSlim _refreshGate = new(3, 3);
    private Currency? _newBaseCurrency;
    private Currency? _newQuoteCurrency;
    private bool _initialized;

    public WatchlistViewModel(
        ICurrencyCatalogService catalog,
        IExchangeRateService rateService,
        ISavedPairStorage savedPairStorage,
        IContentNavigationService contentNavigationService,
        IMenuNavigationService menuNavigationService,
        IAlertService alertService)
    {
        _catalog = catalog;
        _rateService = rateService;
        _savedPairStorage = savedPairStorage;
        _contentNavigationService = contentNavigationService;
        _menuNavigationService = menuNavigationService;
        _alertService = alertService;

        LoadCommand = new AsyncRelayCommand(ActivateAsync);
        RefreshCommand = new AsyncRelayCommand(() => LoadRowsAsync(true));
        AddPairCommand = new AsyncRelayCommand(AddPairAsync);
        DeletePairCommand = new AsyncRelayCommand<SavedPairRate>(DeletePairAsync);
        MoveUpCommand = new AsyncRelayCommand<SavedPairRate>(p => MoveAsync(p, -1));
        MoveDownCommand = new AsyncRelayCommand<SavedPairRate>(p => MoveAsync(p, 1));
        ShowDetailCommand = new RelayCommand<SavedPairRate>(ShowDetail);
        UseConverterCommand = new RelayCommand<SavedPairRate>(UseConverter);
        RetryCommand = new AsyncRelayCommand(RetryAsync);
    }

    public ObservableCollection<Currency> Currencies { get; } = [];

    public ObservableCollection<SavedPairRate> Rows { get; } = [];

    public override string HeaderTitle => "常用货币对";

    public Currency? NewBaseCurrency
    {
        get => _newBaseCurrency;
        set => SetProperty(ref _newBaseCurrency, value);
    }

    public Currency? NewQuoteCurrency
    {
        get => _newQuoteCurrency;
        set => SetProperty(ref _newQuoteCurrency, value);
    }

    public bool IsEmpty => Rows.Count == 0;

    public IAsyncRelayCommand LoadCommand { get; }

    public IAsyncRelayCommand RefreshCommand { get; }

    public IAsyncRelayCommand AddPairCommand { get; }

    public IAsyncRelayCommand<SavedPairRate> DeletePairCommand { get; }

    public IAsyncRelayCommand<SavedPairRate> MoveUpCommand { get; }

    public IAsyncRelayCommand<SavedPairRate> MoveDownCommand { get; }

    public IRelayCommand<SavedPairRate> ShowDetailCommand { get; }

    public IRelayCommand<SavedPairRate> UseConverterCommand { get; }

    public IAsyncRelayCommand RetryCommand { get; }

    private Task ActivateAsync() =>
        _initialized ? LoadRowsAsync(false) : InitializeAsync();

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

            NewBaseCurrency = FindCurrency("CNY") ?? Currencies.FirstOrDefault();
            NewQuoteCurrency = FindCurrency("USD") ?? Currencies.FirstOrDefault();
            _initialized = true;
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

        if (_initialized)
        {
            await LoadRowsAsync(false);
        }
    }

    public async Task LoadRowsAsync(bool forceRefresh)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        var operation = BeginOperation();
        try
        {
            await ReloadRowsCoreAsync(forceRefresh, operation.Token);
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
        }
        finally
        {
            IsBusy = false;
            await CompleteOperationAsync(operation);
        }
    }

    public async Task AddPairAsync()
    {
        if (IsBusy)
        {
            return;
        }

        if (NewBaseCurrency is null || NewQuoteCurrency is null)
        {
            ErrorMessage = "请选择基准币种和目标币种。";
            return;
        }

        if (string.Equals(
                NewBaseCurrency.Code,
                NewQuoteCurrency.Code,
                StringComparison.OrdinalIgnoreCase))
        {
            ErrorMessage = "基准币种和目标币种不能相同。";
            return;
        }

        IsBusy = true;
        var operation = BeginOperation();
        try
        {
            var added = await _savedPairStorage.AddAsync(
                new CurrencyPair(NewBaseCurrency.Code, NewQuoteCurrency.Code),
                operation.Token);
            await ReloadRowsCoreAsync(false, operation.Token);
            StatusText = added
                ? $"{NewBaseCurrency.Code}/{NewQuoteCurrency.Code} 已添加"
                : $"{NewBaseCurrency.Code}/{NewQuoteCurrency.Code} 已存在";
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"添加常用货币对失败：{ex.Message}";
        }
        finally
        {
            IsBusy = false;
            await CompleteOperationAsync(operation);
        }
    }

    public async Task DeletePairAsync(SavedPairRate? row)
    {
        if (row is null || IsBusy)
        {
            return;
        }

        var confirmed = await _alertService.ConfirmAsync(
            "删除常用货币对",
            $"确定删除 {row.Pair.PairText} 吗？");
        if (!confirmed)
        {
            return;
        }

        IsBusy = true;
        var operation = BeginOperation();
        try
        {
            await _savedPairStorage.DeleteAsync(
                row.Pair.Id,
                operation.Token);
            await ReloadRowsCoreAsync(false, operation.Token);
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"删除常用货币对失败：{ex.Message}";
        }
        finally
        {
            IsBusy = false;
            await CompleteOperationAsync(operation);
        }
    }

    public async Task MoveAsync(SavedPairRate? row, int direction)
    {
        if (row is null || IsBusy)
        {
            return;
        }

        IsBusy = true;
        var operation = BeginOperation();
        try
        {
            await _savedPairStorage.MoveAsync(
                row.Pair.Id,
                direction,
                operation.Token);
            await ReloadRowsCoreAsync(false, operation.Token);
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"调整常用货币对顺序失败：{ex.Message}";
        }
        finally
        {
            IsBusy = false;
            await CompleteOperationAsync(operation);
        }
    }

    public void ShowDetail(SavedPairRate? row)
    {
        if (row is null)
        {
            return;
        }

        _contentNavigationService.NavigateTo(
            ContentNavigationConstant.CurrencyDetailView,
            new CurrencyPairParameter(
                new CurrencyPair(
                    row.Pair.BaseCurrency,
                    row.Pair.QuoteCurrency)));
    }

    public void UseConverter(SavedPairRate? row)
    {
        if (row is null)
        {
            return;
        }

        _menuNavigationService.NavigateTo(
            MenuNavigationConstant.ConverterView,
            new CurrencyPairParameter(
                new CurrencyPair(
                    row.Pair.BaseCurrency,
                    row.Pair.QuoteCurrency)));
    }

    private Currency? FindCurrency(string code) =>
        Currencies.FirstOrDefault(
            p => string.Equals(p.Code, code, StringComparison.OrdinalIgnoreCase));

    private async Task RetryAsync()
    {
        if (!_initialized || Currencies.Count == 0)
        {
            await InitializeAsync();
            return;
        }

        await LoadRowsAsync(true);
    }

    private async Task ReloadRowsCoreAsync(
        bool forceRefresh,
        CancellationToken cancellationToken)
    {
        ClearError();
        try
        {
            var pairs = await _savedPairStorage.GetAllAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            var requestedBases = pairs
                .Select(p => p.BaseCurrency)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            var requestedSnapshots = requestedBases.Select(async baseCode =>
            {
                await _refreshGate.WaitAsync(cancellationToken);
                try
                {
                    return (
                        BaseCode: baseCode,
                        Snapshot: await _rateService.GetLatestAsync(
                            baseCode,
                            forceRefresh,
                            cancellationToken),
                        Error: (string?)null);
                }
                catch (OperationCanceledException)
                    when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    return (
                        BaseCode: baseCode,
                        Snapshot: (ExchangeRateSnapshot?)null,
                        Error: ex.Message);
                }
                finally
                {
                    _refreshGate.Release();
                }
            });
            var snapshotResults = await Task.WhenAll(requestedSnapshots);
            cancellationToken.ThrowIfCancellationRequested();
            var snapshots = snapshotResults
                .Where(p => p.Snapshot is not null)
                .ToDictionary(
                    p => p.BaseCode,
                    p => p.Snapshot!,
                    StringComparer.OrdinalIgnoreCase);
            var failedCount = snapshotResults.Count(p => p.Snapshot is null);

            Rows.Clear();
            foreach (var pair in pairs)
            {
                if (!snapshots.TryGetValue(pair.BaseCurrency, out var snapshot))
                {
                    Rows.Add(new SavedPairRate
                    {
                        Pair = pair,
                        RateText = "暂无汇率",
                        DataDateText = "汇率加载失败"
                    });
                    continue;
                }

                var rate = snapshot.GetRate(pair.QuoteCurrency);
                Rows.Add(new SavedPairRate
                {
                    Pair = pair,
                    RateText = rate > 0
                        ? $"1 {pair.BaseCurrency} ≈ {FormattingHelper.FormatRate(rate)} {pair.QuoteCurrency}"
                        : "暂无汇率",
                    DataDateText =
                        $"{FormattingHelper.FormatDate(snapshot.GetRateDate(pair.QuoteCurrency))} · {DataStatus(snapshot.IsFromCache, snapshot.IsStale)} · 来源 Frankfurter" +
                        (snapshot.RefreshFailed ? " · 刷新失败" : string.Empty)
                });
            }

            OnPropertyChanged(nameof(IsEmpty));
            StatusText = Rows.Count == 0 ? "还没有常用货币对" : $"已保存 {Rows.Count} 个货币对";
            if (failedCount > 0)
            {
                ErrorMessage = $"{failedCount} 个基准币种的汇率加载失败，其他货币对仍可查看。";
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"加载常用货币对失败：{ex.Message}";
        }
    }

    private static string DataStatus(bool cached, bool stale) =>
        stale ? "过期缓存" : cached ? "本地缓存" : "在线数据";
}
