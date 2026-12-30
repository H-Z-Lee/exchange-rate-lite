using ExchangeRateLite.Library.Models;

namespace ExchangeRateLite.Library.Services;

public sealed class CurrencyCartService : ICurrencyCartService
{
    private readonly ILocalDatabase _database;
    private readonly IDateTimeProvider _clock;

    public CurrencyCartService(ILocalDatabase database, IDateTimeProvider clock)
    {
        _database = database;
        _clock = clock;
    }

    public async Task<IReadOnlyList<CurrencyCartItem>> GetItemsAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _database.InitializeAsync();
        var connection = await _database.GetConnectionAsync();
        return await connection.Table<CurrencyCartItem>()
            .OrderBy(p => p.SortOrder)
            .ThenBy(p => p.Id)
            .ToListAsync();
    }

    public async Task<bool> SaveItemAsync(
        CurrencyCartItem item,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(item.CurrencyCode))
        {
            throw new ArgumentException("购物车项目必须指定币种。", nameof(item));
        }

        if (item.UnitPrice <= 0 ||
            item.Quantity <= 0 ||
            item.Quantity != decimal.Truncate(item.Quantity))
        {
            throw new ArgumentException(
                "单价必须大于零，数量必须是大于零的整数。",
                nameof(item));
        }

        cancellationToken.ThrowIfCancellationRequested();
        await _database.InitializeAsync();
        var connection = await _database.GetConnectionAsync();
        if (item.Id == 0)
        {
            var all = await connection.Table<CurrencyCartItem>().ToListAsync();
            item.SortOrder = all.Select(p => p.SortOrder).DefaultIfEmpty(0).Max() + 1;
            item.CreatedAt = _clock.Now;
            await connection.InsertAsync(item);
            return true;
        }

        return await connection.UpdateAsync(item) > 0;
    }

    public async Task DeleteItemAsync(int id, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _database.InitializeAsync();
        var connection = await _database.GetConnectionAsync();
        await connection.DeleteAsync<CurrencyCartItem>(id);
    }

    public async Task ClearAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _database.InitializeAsync();
        var connection = await _database.GetConnectionAsync();
        await connection.DeleteAllAsync<CurrencyCartItem>();
    }

    public CurrencyCartSummary Calculate(
        IReadOnlyList<CurrencyCartItem> items,
        ExchangeRateSnapshot? rateSnapshot,
        string settlementCurrency)
    {
        var settlement = settlementCurrency.ToUpperInvariant();
        var summary = new CurrencyCartSummary { SettlementCurrency = settlement };
        foreach (var item in items)
        {
            var rate = string.Equals(item.CurrencyCode, settlement, StringComparison.OrdinalIgnoreCase)
                ? 1m
                : rateSnapshot?.GetRate(item.CurrencyCode) ?? 0m;
            var line = new CurrencyCartLine { Item = item, IsValid = false };
            try
            {
                line.OriginalSubtotal = item.UnitPrice * item.Quantity;
                if (rate > 0)
                {
                    var subtotal = line.OriginalSubtotal / rate;
                    summary.Total += subtotal;
                    line.SettlementSubtotal = subtotal;
                    line.IsValid = true;
                }
                else
                {
                    line.StatusText = "缺少该币种汇率";
                }
            }
            catch (OverflowException)
            {
                line.StatusText = line.OriginalSubtotal == 0m
                    ? "原币小计超出可计算范围"
                    : "结算金额超出可计算范围";
            }

            summary.HasInvalidItems |= !line.IsValid;
            summary.Lines.Add(line);
        }

        return summary;
    }
}
