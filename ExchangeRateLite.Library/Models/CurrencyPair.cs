namespace ExchangeRateLite.Library.Models;

public readonly record struct CurrencyPair
{
    public CurrencyPair(string baseCurrency, string quoteCurrency)
    {
        BaseCurrency = (baseCurrency ?? string.Empty).Trim().ToUpperInvariant();
        QuoteCurrency = (quoteCurrency ?? string.Empty).Trim().ToUpperInvariant();
    }

    public string BaseCurrency { get; }

    public string QuoteCurrency { get; }

    public override string ToString() => $"{BaseCurrency} / {QuoteCurrency}";
}
