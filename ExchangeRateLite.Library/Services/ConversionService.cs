using ExchangeRateLite.Library.Models;

namespace ExchangeRateLite.Library.Services;

public sealed class ConversionService : IConversionService
{
    public ConversionResult Convert(decimal amount, decimal rate)
    {
        if (amount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "金额必须大于零。");
        }

        if (rate <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(rate), "汇率必须大于零。");
        }

        return new ConversionResult
        {
            Amount = amount,
            Rate = rate,
            Result = amount * rate
        };
    }

    public ConversionRecord BuildHistoryRecord(
        CurrencyPair pair,
        decimal amount,
        decimal rate,
        decimal result,
        DateTime createdAt) => new()
        {
            BaseCurrency = pair.BaseCurrency,
            QuoteCurrency = pair.QuoteCurrency,
            Amount = amount,
            Rate = rate,
            Result = result,
            CreatedAt = createdAt
        };
}
