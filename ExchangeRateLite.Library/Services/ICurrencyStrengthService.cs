using ExchangeRateLite.Library.Models;

namespace ExchangeRateLite.Library.Services;

public interface ICurrencyStrengthService
{
    IReadOnlyList<StrengthEntry> Rank(
        RateRangeSnapshot snapshot,
        IReadOnlyList<Currency> currencies);
}
