using ExchangeRateLite.Library.Models;

namespace ExchangeRateLite.Library.Services;

public interface IConversionService
{
    ConversionResult Convert(decimal amount, decimal rate);

    ConversionRecord BuildHistoryRecord(
        CurrencyPair pair,
        decimal amount,
        decimal rate,
        decimal result,
        DateTime createdAt);
}
