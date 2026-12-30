namespace ExchangeRateLite.Library.Models;

public sealed class CurrencyCartLine
{
    public CurrencyCartItem Item { get; set; } = new();

    public decimal OriginalSubtotal { get; set; }

    public decimal SettlementSubtotal { get; set; }

    public bool IsValid { get; set; } = true;

    public string StatusText { get; set; } = string.Empty;

}
