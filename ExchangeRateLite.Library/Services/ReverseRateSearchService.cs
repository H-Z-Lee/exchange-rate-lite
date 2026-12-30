using ExchangeRateLite.Library.Models;

namespace ExchangeRateLite.Library.Services;

public sealed class ReverseRateSearchService : IReverseRateSearchService
{
    public IReadOnlyList<ReverseSearchMatch> Search(
        ExchangeRateSnapshot snapshot,
        IReadOnlyList<Currency> currencies,
        decimal baseAmount,
        decimal targetAmount,
        decimal tolerancePercent)
    {
        if (baseAmount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(baseAmount), "基准金额必须大于零。");
        }

        if (targetAmount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(targetAmount), "目标数值必须大于零。");
        }

        if (tolerancePercent < 0 || tolerancePercent > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(tolerancePercent), "误差范围必须介于 0 和 100 之间。");
        }

        var toleranceRatio = tolerancePercent / 100m;
        var result = new List<ReverseSearchMatch>();
        foreach (var currency in currencies)
        {
            if (string.Equals(
                    currency.Code,
                    snapshot.BaseCurrency,
                    StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var rate = snapshot.GetRate(currency.Code);
            if (rate <= 0)
            {
                continue;
            }

            var actual = baseAmount * rate;
            var difference = actual - targetAmount;
            var relativeError = Math.Abs(difference) / targetAmount;
            result.Add(new ReverseSearchMatch
            {
                Currency = currency,
                ActualAmount = actual,
                TargetAmount = targetAmount,
                RelativeError = relativeError,
                Difference = difference,
                Direction = difference > 0 ? 1 : difference < 0 ? -1 : 0,
                IsHit = relativeError <= toleranceRatio,
                DataDate = snapshot.GetRateDate(currency.Code)
            });
        }

        return result
            .OrderBy(p => p.RelativeError)
            .ThenBy(p => p.Currency.Code)
            .ToList();
    }
}
