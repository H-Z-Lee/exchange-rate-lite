using ExchangeRateLite.Library.Models;

namespace ExchangeRateLite.Library.Services;

public interface ICurrencyCartService
{
    Task<IReadOnlyList<CurrencyCartItem>> GetItemsAsync(CancellationToken cancellationToken = default);

    Task<bool> SaveItemAsync(CurrencyCartItem item, CancellationToken cancellationToken = default);

    Task DeleteItemAsync(int id, CancellationToken cancellationToken = default);

    Task ClearAsync(CancellationToken cancellationToken = default);

    CurrencyCartSummary Calculate(
        IReadOnlyList<CurrencyCartItem> items,
        ExchangeRateSnapshot? rateSnapshot,
        string settlementCurrency);
}
