using ExchangeRateLite.Library.Models;

namespace ExchangeRateLite.Library.Services;

public sealed class CurrencyStrengthService : ICurrencyStrengthService
{
    public IReadOnlyList<StrengthEntry> Rank(
        RateRangeSnapshot snapshot,
        IReadOnlyList<Currency> currencies)
    {
        var currencyMap = currencies.ToDictionary(
            p => p.Code,
            p => p,
            StringComparer.OrdinalIgnoreCase);
        var dates = snapshot.Items
            .SelectMany(item => item.Rates
                .Where(rate => rate.Value > 0 &&
                    currencyMap.ContainsKey(rate.Key) &&
                    !string.Equals(rate.Key, snapshot.BaseCurrency, StringComparison.OrdinalIgnoreCase))
                .Select(rate => (item.Date, Quote: rate.Key, Rate: rate.Value)))
            .GroupBy(p => p.Date)
            .OrderBy(p => p.Key)
            .TakeLast(2)
            .ToList();
        if (dates.Count < 2)
        {
            return [];
        }

        var previous = dates[0]
            .GroupBy(p => p.Quote, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(p => p.Key, p => p.Max(x => x.Rate), StringComparer.OrdinalIgnoreCase);
        return dates[1]
            .GroupBy(p => p.Quote, StringComparer.OrdinalIgnoreCase)
            .Where(p => previous.ContainsKey(p.Key))
            .Select(p => (Quote: p.Key, Previous: previous[p.Key], Current: p.Max(x => x.Rate)))
            .Select(p => new StrengthEntry
            {
                Currency = currencyMap[p.Quote],
                PreviousRate = p.Previous,
                PreviousDate = dates[0].Key,
                CurrentRate = p.Current,
                CurrentDate = dates[1].Key,
                ChangePercent = (p.Current / p.Previous - 1m) * 100m
            })
            .OrderByDescending(p => p.ChangePercent)
            .ThenBy(p => p.Currency.Code)
            .ToList();
    }
}
