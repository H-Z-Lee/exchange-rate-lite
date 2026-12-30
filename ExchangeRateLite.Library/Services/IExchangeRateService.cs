using ExchangeRateLite.Library.Models;

namespace ExchangeRateLite.Library.Services;

public interface IExchangeRateService
{
    Task<ExchangeRateSnapshot> GetLatestAsync(
        string baseCurrency,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default,
        bool allowStaleCache = false);

    Task<RateRangeSnapshot> GetRangeAsync(
        string baseCurrency,
        DateOnly startDate,
        DateOnly endDate,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default,
        IReadOnlyCollection<string>? quoteCurrencies = null);
}
