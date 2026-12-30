namespace ExchangeRateLite.Library.Models;

public sealed class CurrencyPairParameter
{
    public CurrencyPairParameter()
    {
    }

    public CurrencyPairParameter(CurrencyPair pair, decimal? amount = null)
    {
        Pair = pair;
        Amount = amount;
    }

    public CurrencyPair Pair { get; set; }

    public decimal? Amount { get; set; }
}
