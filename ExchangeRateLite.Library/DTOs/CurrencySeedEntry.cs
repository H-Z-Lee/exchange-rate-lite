namespace ExchangeRateLite.Library.DTOs;

internal sealed class CurrencySeedEntry
{
    public string DisplayName { get; set; } = string.Empty;

    public string Symbol { get; set; } = string.Empty;

    public int DecimalDigits { get; set; } = 2;
}
