using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using ExchangeRateLite.Library.Helpers;
using ExchangeRateLite.Library.Models;
using ExchangeRateLite.Library.Services;

namespace ExchangeRateLite.Library.ViewModels;

public sealed class MultiCurrencyCartViewModel : ViewModelBase
{
    private readonly ICurrencyCatalogService _catalog;
    private readonly IExchangeRateService _rateService;
    private readonly ICurrencyCartService _cartService;
    private readonly IPreferenceStorage _preferenceStorage;
    private readonly IAlertService _alertService;
    private Currency? _selectedSettlementCurrency;
    private Currency? _itemCurrency;
    private string _itemLabel = string.Empty;
    private string _unitPriceText = string.Empty;
    private string _quantityText = "1";
    private int _editingItemId;
    private string _totalText = "—";
    private string _dataInfo = string.Empty;
    private string _effectiveItemCountText = string.Empty;
    private bool _hasInvalidItems;
    private bool _initialized;
    private int _decimalPlaces = 2;
    private IReadOnlyList<CurrencyCartItem> _items = [];

    public MultiCurrencyCartViewModel(
        ICurrencyCatalogService catalog,
        IExchangeRateService rateService,
        ICurrencyCartService cartService,
        IPreferenceStorage preferenceStorage,
        IAlertService alertService)
    {
        _catalog = catalog;
        _rateService = rateService;
        _cartService = cartService;
        _preferenceStorage = preferenceStorage;
        _alertService = alertService;

        LoadCommand = new AsyncRelayCommand(InitializeAsync);
        SaveItemCommand = new AsyncRelayCommand(SaveItemAsync);
        DeleteItemCommand = new AsyncRelayCommand<CartLineRow>(DeleteItemAsync);
        EditItemCommand = new RelayCommand<CartLineRow>(EditItem);
        CancelEditCommand = new RelayCommand(ClearForm);
        SettlementChangedCommand = new AsyncRelayCommand(() => RecalculateAsync(false));
        RefreshCommand = new AsyncRelayCommand(() => RecalculateAsync(true));
        ClearCommand = new AsyncRelayCommand(ClearAsync);
        RetryCommand = new AsyncRelayCommand(RetryAsync);
    }

    public ObservableCollection<Currency> Currencies { get; } = [];

    public ObservableCollection<CartLineRow> Lines { get; } = [];

    public override string HeaderTitle => "多币种购物车";

    public Currency? SelectedSettlementCurrency
    {
        get => _selectedSettlementCurrency;
        set => SetProperty(ref _selectedSettlementCurrency, value);
    }

    public Currency? ItemCurrency
    {
        get => _itemCurrency;
        set => SetProperty(ref _itemCurrency, value);
    }

    public string ItemLabel
    {
        get => _itemLabel;
        set => SetProperty(ref _itemLabel, value);
    }

    public string UnitPriceText
    {
        get => _unitPriceText;
        set => SetProperty(ref _unitPriceText, value);
    }

    public string QuantityText
    {
        get => _quantityText;
        set => SetProperty(ref _quantityText, value);
    }

    public bool IsEditing => _editingItemId > 0;

    public string FormTitle => IsEditing ? "编辑项目" : "添加项目";

    public string TotalText
    {
        get => _totalText;
        private set => SetProperty(ref _totalText, value);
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

    public string EffectiveItemCountText
    {
        get => _effectiveItemCountText;
        private set => SetProperty(ref _effectiveItemCountText, value);
    }

    public bool HasInvalidItems
    {
        get => _hasInvalidItems;
        private set => SetProperty(ref _hasInvalidItems, value);
    }

    public bool IsEmpty => Lines.Count == 0;

    public IAsyncRelayCommand LoadCommand { get; }

    public IAsyncRelayCommand SaveItemCommand { get; }

    public IAsyncRelayCommand<CartLineRow> DeleteItemCommand { get; }

    public IRelayCommand<CartLineRow> EditItemCommand { get; }

    public IRelayCommand CancelEditCommand { get; }

    public IAsyncRelayCommand SettlementChangedCommand { get; }

    public IAsyncRelayCommand RefreshCommand { get; }

    public IAsyncRelayCommand ClearCommand { get; }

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
            _decimalPlaces = preferences.DecimalPlaces is >= 0 and <= 8
                ? preferences.DecimalPlaces
                : 2;
            SelectedSettlementCurrency =
                FindCurrency(preferences.DefaultBaseCurrency)
                ?? Currencies.FirstOrDefault(p => p.Code == "CNY")
                ?? Currencies.FirstOrDefault();
            ItemCurrency = SelectedSettlementCurrency;
            await ReloadItemsAsync(operation.Token);
            _initialized = true;
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"加载购物车失败：{ex.Message}";
        }
        finally
        {
            IsBusy = false;
            await CompleteOperationAsync(operation);
        }
    }

    public async Task SaveItemAsync()
    {
        if (IsBusy)
        {
            return;
        }

        ClearError();
        if (ItemCurrency is null)
        {
            ErrorMessage = "请选择项目币种。";
            return;
        }

        if (!FormattingHelper.TryParseAmount(UnitPriceText, out var price) || price <= 0)
        {
            ErrorMessage = "请输入大于零的单价，不要使用千位分隔符。";
            return;
        }

        if (!FormattingHelper.TryParseAmount(QuantityText, out var quantity) ||
            quantity <= 0 ||
            quantity != decimal.Truncate(quantity))
        {
            ErrorMessage = "数量必须是大于零且不含千位分隔符的整数。";
            return;
        }

        if (quantity > 1m && price > decimal.MaxValue / quantity)
        {
            ErrorMessage = "单价与数量的乘积超出可计算范围。";
            return;
        }

        var editingItemId = _editingItemId;
        var existing = _items.FirstOrDefault(p => p.Id == editingItemId);
        if (editingItemId > 0 && existing is null)
        {
            ErrorMessage = "正在编辑的项目已不存在，请重新选择项目。";
            ClearForm();
            return;
        }

        IsBusy = true;
        var operation = BeginOperation();
        var persisted = false;
        try
        {
            var item = new CurrencyCartItem
            {
                Id = existing?.Id ?? 0,
                CreatedAt = existing?.CreatedAt ?? default,
                SortOrder = existing?.SortOrder ?? 0,
                Label = ItemLabel.Trim(),
                CurrencyCode = ItemCurrency.Code,
                UnitPrice = price,
                Quantity = quantity
            };
            var saved = await _cartService.SaveItemAsync(item, operation.Token);
            operation.Token.ThrowIfCancellationRequested();
            if (!saved)
            {
                ErrorMessage = "购物车项目已不存在，本次保存未生效。";
                ClearForm();
                return;
            }

            persisted = true;
            ClearForm();
            await ReloadItemsAsync(operation.Token);
            StatusText = $"购物车项目已保存。{StatusText}";
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"保存项目失败：{ex.Message}";
        }
        finally
        {
            IsBusy = false;
            await CompleteOperationAsync(operation);
        }

        if (persisted && HasError)
        {
            ErrorMessage = $"项目已保存，但列表刷新失败：{ErrorMessage}";
        }
    }

    public async Task DeleteItemAsync(CartLineRow? row)
    {
        if (row is null || IsBusy)
        {
            return;
        }

        var confirmed = await _alertService.ConfirmAsync(
            "删除项目",
            $"确定删除“{row.Label}”吗？");
        if (!confirmed)
        {
            return;
        }

        IsBusy = true;
        var operation = BeginOperation();
        var persisted = false;
        ClearError();
        try
        {
            await _cartService.DeleteItemAsync(
                row.Line.Item.Id,
                operation.Token);
            operation.Token.ThrowIfCancellationRequested();
            persisted = true;
            if (row.Line.Item.Id == _editingItemId)
            {
                ClearForm();
            }

            await ReloadItemsAsync(operation.Token);
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"删除失败：{ex.Message}";
        }
        finally
        {
            IsBusy = false;
            await CompleteOperationAsync(operation);
        }

        if (persisted && HasError)
        {
            ErrorMessage = $"项目已删除，但列表刷新失败：{ErrorMessage}";
        }
    }

    public void EditItem(CartLineRow? row)
    {
        if (row is null)
        {
            return;
        }

        _editingItemId = row.Line.Item.Id;
        ItemLabel = row.Line.Item.Label;
        ItemCurrency = FindCurrency(row.Line.Item.CurrencyCode);
        UnitPriceText = FormattingHelper.FormatInputAmount(
            row.Line.Item.UnitPrice);
        QuantityText = FormattingHelper.FormatInputAmount(
            row.Line.Item.Quantity);
        OnPropertyChanged(nameof(IsEditing));
        OnPropertyChanged(nameof(FormTitle));
    }

    public void ClearForm()
    {
        _editingItemId = 0;
        ItemLabel = string.Empty;
        UnitPriceText = string.Empty;
        QuantityText = "1";
        ItemCurrency = SelectedSettlementCurrency ?? Currencies.FirstOrDefault();
        OnPropertyChanged(nameof(IsEditing));
        OnPropertyChanged(nameof(FormTitle));
    }

    public async Task RecalculateAsync(bool forceRefresh = false)
    {
        if (SelectedSettlementCurrency is null || IsBusy)
        {
            return;
        }

        IsBusy = true;
        var operation = BeginOperation();
        try
        {
            ClearError();
            await RecalculateCoreAsync(forceRefresh, operation.Token);
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"重新计算失败：{ex.Message}";
        }
        finally
        {
            IsBusy = false;
            await CompleteOperationAsync(operation);
        }
    }

    public async Task ClearAsync()
    {
        if (_items.Count == 0 || IsBusy)
        {
            return;
        }

        var confirmed = await _alertService.ConfirmAsync(
            "清空购物车",
            "确定删除购物车中的所有项目吗？");
        if (!confirmed)
        {
            return;
        }

        IsBusy = true;
        var operation = BeginOperation();
        var persisted = false;
        ClearError();
        try
        {
            await _cartService.ClearAsync(operation.Token);
            operation.Token.ThrowIfCancellationRequested();
            persisted = true;
            ClearForm();
            await ReloadItemsAsync(operation.Token);
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"清空失败：{ex.Message}";
        }
        finally
        {
            IsBusy = false;
            await CompleteOperationAsync(operation);
        }

        if (persisted && HasError)
        {
            ErrorMessage = $"购物车已清空，但列表刷新失败：{ErrorMessage}";
        }
    }

    private async Task ReloadItemsAsync(CancellationToken cancellationToken)
    {
        var items = await _cartService.GetItemsAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        _items = items;
        RenderLocalItems();
        await RecalculateCoreAsync(false, cancellationToken);
    }

    private async Task RecalculateCoreAsync(
        bool forceRefresh,
        CancellationToken cancellationToken)
    {
        while (_items.Count > 0 && SelectedSettlementCurrency is { } settlement)
        {
            if (_items.All(item => string.Equals(
                    item.CurrencyCode, settlement.Code, StringComparison.OrdinalIgnoreCase)))
            {
                RenderSummary(_cartService.Calculate(_items, null, settlement.Code), null);
                return;
            }

            ExchangeRateSnapshot? snapshot = null;
            string? rateError = null;
            try
            {
                snapshot = await _rateService.GetLatestAsync(
                    settlement.Code, forceRefresh, cancellationToken);
            }
            catch (Exception ex)
            {
                cancellationToken.ThrowIfCancellationRequested();
                rateError = ex.Message;
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (SelectedSettlementCurrency?.Code == settlement.Code)
            {
                var summary = _cartService.Calculate(_items, snapshot, settlement.Code);
                RenderSummary(summary, snapshot, rateError);
                return;
            }
        }

        RenderLocalItems();
    }

    private async Task RetryAsync()
    {
        if (!_initialized || Currencies.Count == 0)
        {
            await InitializeAsync();
            return;
        }

        await RecalculateAsync(true);
    }

    private void RenderLocalItems()
    {
        RenderLines(_items.Select(CreateLocalLine), string.Empty);
        TotalText = _items.Count == 0
            ? FormattingHelper.FormatAmount(0m, SelectedSettlementCurrency, _decimalPlaces)
            : "—";
        EffectiveItemCountText = $"共 {_items.Count} 个项目";
        HasInvalidItems = false;
        DataInfo = string.Empty;
        StatusText = _items.Count == 0 ? "购物车为空" : "等待汇率，暂未结算";
    }

    private static CurrencyCartLine CreateLocalLine(CurrencyCartItem item)
    {
        var line = new CurrencyCartLine { Item = item, IsValid = false };
        try
        {
            line.OriginalSubtotal = item.UnitPrice * item.Quantity;
        }
        catch (OverflowException)
        {
            line.StatusText = "原币小计超出可计算范围";
        }
        return line;
    }

    private void RenderLines(IEnumerable<CurrencyCartLine> lines, string settlementCode)
    {
        Lines.Clear();
        foreach (var line in lines)
        {
            var currency = FindCurrency(line.Item.CurrencyCode);
            Lines.Add(new CartLineRow
            {
                Line = line,
                UnitPriceText =
                    $"{FormattingHelper.FormatAmount(line.Item.UnitPrice, currency, _decimalPlaces)} {line.Item.CurrencyCode}",
                QuantityText = line.Item.Quantity.ToString("0", System.Globalization.CultureInfo.InvariantCulture),
                OriginalText = line.OriginalSubtotal == 0m && line.StatusText.Length > 0
                    ? "—"
                    : $"{FormattingHelper.FormatAmount(line.OriginalSubtotal, currency, _decimalPlaces)} {line.Item.CurrencyCode}",
                SettlementText = line.IsValid
                    ? $"{FormattingHelper.FormatAmount(line.SettlementSubtotal, SelectedSettlementCurrency, _decimalPlaces)} {settlementCode}"
                    : string.IsNullOrEmpty(settlementCode) ? "待结算" : "未计入"
            });
        }

        OnPropertyChanged(nameof(IsEmpty));
    }

    private void RenderSummary(
        CurrencyCartSummary summary,
        ExchangeRateSnapshot? snapshot,
        string? rateError = null)
    {
        var validItemCount = summary.Lines.Count(p => p.IsValid);
        var hasNoSettlement = snapshot is null && validItemCount == 0;
        RenderLines(summary.Lines, hasNoSettlement ? string.Empty : summary.SettlementCurrency);
        TotalText = hasNoSettlement
            ? "—"
            : $"{FormattingHelper.FormatAmount(summary.Total, SelectedSettlementCurrency, _decimalPlaces)} {summary.SettlementCurrency}";
        EffectiveItemCountText = $"有效项目 {validItemCount}/{summary.Lines.Count}";
        HasInvalidItems = summary.HasInvalidItems;

        if (snapshot is null)
        {
            DataInfo = validItemCount > 0 ? "同币种项目按固定汇率 1 结算" : string.Empty;
            if (rateError is not null)
            {
                var rateMessage = $"汇率暂不可用：{rateError}";
                DataInfo = validItemCount > 0 ? $"{DataInfo} · {rateMessage}" : rateMessage;
            }
        }
        else
        {
            var rateDates = summary.Lines
                .Where(p => p.IsValid && !string.Equals(p.Item.CurrencyCode,
                    summary.SettlementCurrency, StringComparison.OrdinalIgnoreCase))
                .Select(p => snapshot.GetRateDate(p.Item.CurrencyCode))
                .Distinct()
                .OrderBy(p => p)
                .Select(FormattingHelper.FormatDate)
                .ToList();
            DataInfo =
                $"汇率日期 {(rateDates.Count == 0 ? "—" : string.Join("、", rateDates))} · {DataStatus(snapshot.IsFromCache, snapshot.IsStale)} · 来源 Frankfurter" +
                (snapshot.RefreshFailed ? " · 刷新失败，已回退缓存" : string.Empty);
        }

        StatusText = hasNoSettlement
            ? "可继续管理本地项目，合计暂不可用"
            : summary.HasInvalidItems ? "部分项目未计入总计"
            : Lines.Count == 0 ? "购物车为空" : "合计已更新";
    }

    private Currency? FindCurrency(string code) =>
        Currencies.FirstOrDefault(
            p => string.Equals(p.Code, code, StringComparison.OrdinalIgnoreCase));

    private static string DataStatus(bool cached, bool stale) =>
        stale ? "过期缓存" : cached ? "本地缓存" : "在线数据";
}
