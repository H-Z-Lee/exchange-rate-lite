namespace ExchangeRateLite.Library.Models;

public sealed class AppPreferences
{
    public string DefaultBaseCurrency { get; set; } = "CNY";

    public string DefaultQuoteCurrency { get; set; } = "USD";

    public int DecimalPlaces { get; set; } = 2;

    public string CachePolicy { get; set; } = "cache-first";
}
