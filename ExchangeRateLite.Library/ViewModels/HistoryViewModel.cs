using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using ExchangeRateLite.Library.Helpers;
using ExchangeRateLite.Library.Models;
using ExchangeRateLite.Library.Services;

namespace ExchangeRateLite.Library.ViewModels;

public sealed class HistoryViewModel : ViewModelBase
{
    private readonly IConversionHistoryStorage _historyStorage;
    private readonly IPreferenceStorage _preferenceStorage;
    private readonly IMenuNavigationService _menuNavigationService;
    private readonly IAlertService _alertService;
    private bool _initialized;

    public HistoryViewModel(
        IConversionHistoryStorage historyStorage,
        IPreferenceStorage preferenceStorage,
        IMenuNavigationService menuNavigationService,
        IAlertService alertService)
    {
        _historyStorage = historyStorage;
        _preferenceStorage = preferenceStorage;
        _menuNavigationService = menuNavigationService;
        _alertService = alertService;
        LoadCommand = new AsyncRelayCommand(InitializeAsync);
        RefreshCommand = new AsyncRelayCommand(ReloadAsync);
        DeleteCommand = new AsyncRelayCommand<HistoryRow>(DeleteAsync);
        ReuseCommand = new RelayCommand<HistoryRow>(Reuse);
        ClearCommand = new AsyncRelayCommand(ClearAsync);
        RetryCommand = new AsyncRelayCommand(ReloadAsync);
    }

    public ObservableCollection<HistoryRow> Records { get; } = [];

    public override string HeaderTitle => "换算历史";

    public bool IsEmpty => Records.Count == 0;

    public IAsyncRelayCommand LoadCommand { get; }

    public IAsyncRelayCommand RefreshCommand { get; }

    public IAsyncRelayCommand<HistoryRow> DeleteCommand { get; }

    public IRelayCommand<HistoryRow> ReuseCommand { get; }

    public IAsyncRelayCommand ClearCommand { get; }

    public IAsyncRelayCommand RetryCommand { get; }

    public async Task InitializeAsync()
    {
        if (_initialized || IsBusy)
        {
            return;
        }

        _initialized = true;
        await ReloadAsync();
    }

    public async Task DeleteAsync(HistoryRow? row)
    {
        if (row is null || IsBusy)
        {
            return;
        }

        var confirmed = await _alertService.ConfirmAsync(
            "删除记录",
            "确定删除这条换算记录吗？");
        if (!confirmed)
        {
            return;
        }

        IsBusy = true;
        var operation = BeginOperation();
        try
        {
            await _historyStorage.DeleteAsync(
                row.Record.Id,
                operation.Token);
            await ReloadCoreAsync(operation.Token);
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"删除历史记录失败：{ex.Message}";
        }
        finally
        {
            IsBusy = false;
            await CompleteOperationAsync(operation);
        }
    }

    public void Reuse(HistoryRow? row)
    {
        if (row is null)
        {
            return;
        }

        var record = row.Record;
        _menuNavigationService.NavigateTo(
            MenuNavigationConstant.ConverterView,
            new CurrencyPairParameter(
                new CurrencyPair(record.BaseCurrency, record.QuoteCurrency),
                record.Amount));
    }

    public async Task ClearAsync()
    {
        if (Records.Count == 0 || IsBusy)
        {
            return;
        }

        var confirmed = await _alertService.ConfirmAsync(
            "清空历史",
            "确定清空全部换算历史吗？此操作无法撤销。");
        if (!confirmed)
        {
            return;
        }

        IsBusy = true;
        var operation = BeginOperation();
        try
        {
            await _historyStorage.ClearAsync(operation.Token);
            await ReloadCoreAsync(operation.Token);
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"清空历史失败：{ex.Message}";
        }
        finally
        {
            IsBusy = false;
            await CompleteOperationAsync(operation);
        }
    }

    public async Task ReloadAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        var operation = BeginOperation();
        try
        {
            await ReloadCoreAsync(operation.Token);
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"加载历史失败：{ex.Message}";
        }
        finally
        {
            IsBusy = false;
            await CompleteOperationAsync(operation);
        }
    }

    private async Task ReloadCoreAsync(CancellationToken cancellationToken)
    {
        var records = await _historyStorage.GetRecentAsync(
            cancellationToken: cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var preferences = await _preferenceStorage.GetPreferencesAsync(
            cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var decimalPlaces = preferences.DecimalPlaces is >= 0 and <= 8
            ? preferences.DecimalPlaces
            : 2;
        Records.Clear();
        foreach (var record in records)
        {
            Records.Add(new HistoryRow
            {
                Record = record,
                AmountText =
                    $"{FormattingHelper.FormatAmount(record.Amount, null, decimalPlaces)} {record.BaseCurrency}",
                ResultText =
                    $"{FormattingHelper.FormatAmount(record.Result, null, decimalPlaces)} {record.QuoteCurrency}"
            });
        }

        OnPropertyChanged(nameof(IsEmpty));
        StatusText = Records.Count == 0 ? "暂无换算历史" : $"共 {Records.Count} 条记录";
        ClearError();
    }
}
