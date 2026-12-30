using ExchangeRateLite.Library.DTOs;

namespace ExchangeRateLite.Library.Services;

public interface IFinancialDataClient
{
    Task<IReadOnlyDictionary<string, CurrencyResponseItem>> GetCurrenciesAsync(
        CancellationToken cancellationToken);

    Task<LatestRatesResponse> GetLatestAsync(string baseCurrency, CancellationToken cancellationToken);

    Task<RangeRatesResponse> GetRangeAsync(
        string baseCurrency,
        DateOnly startDate,
        DateOnly endDate,
        IReadOnlyCollection<string>? quoteCurrencies,
        CancellationToken cancellationToken);
}
