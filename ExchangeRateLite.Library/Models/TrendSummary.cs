namespace ExchangeRateLite.Library.Models;

public sealed class TrendSummary
{
    public decimal First { get; set; }

    public decimal Last { get; set; }

    public decimal High { get; set; }

    public decimal Low { get; set; }

    public decimal Average { get; set; }

    public decimal ChangePercent { get; set; }

    public DateOnly? HighDate { get; set; }

    public DateOnly? LowDate { get; set; }
}
