namespace ExchangeRateLite.Library.Models;

public sealed class ComparisonSeries
{
    public string QuoteCurrency { get; set; } = string.Empty;

    public List<RatePoint> Points { get; set; } = [];

    public decimal ChangePercent { get; set; }
}
