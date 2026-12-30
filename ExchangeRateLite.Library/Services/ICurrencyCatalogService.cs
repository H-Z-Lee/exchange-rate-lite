using ExchangeRateLite.Library.Models;

namespace ExchangeRateLite.Library.Services;

public interface ICurrencyCatalogService
{
    Task<IReadOnlyList<Currency>> GetCurrenciesAsync(
        bool forceRefresh = false,
        CancellationToken cancellationToken = default);

    Task<CurrencyCatalogRefreshResult> RefreshAsync(
        CancellationToken cancellationToken = default);
}
