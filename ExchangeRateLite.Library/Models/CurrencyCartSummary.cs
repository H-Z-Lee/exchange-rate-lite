namespace ExchangeRateLite.Library.Models;

public sealed class CurrencyCartSummary
{
    public string SettlementCurrency { get; set; } = string.Empty;

    public decimal Total { get; set; }

    public bool HasInvalidItems { get; set; }

    public List<CurrencyCartLine> Lines { get; set; } = [];
}
