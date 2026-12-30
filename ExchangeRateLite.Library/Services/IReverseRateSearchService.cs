using ExchangeRateLite.Library.Models;

namespace ExchangeRateLite.Library.Services;

public interface IReverseRateSearchService
{
    IReadOnlyList<ReverseSearchMatch> Search(
        ExchangeRateSnapshot snapshot,
        IReadOnlyList<Currency> currencies,
        decimal baseAmount,
        decimal targetAmount,
        decimal tolerancePercent);
}
