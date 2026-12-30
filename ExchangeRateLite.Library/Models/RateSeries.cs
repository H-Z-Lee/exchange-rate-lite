namespace ExchangeRateLite.Library.Models;

public sealed class RateSeries
{
    public string BaseCurrency { get; set; } = string.Empty;

    public string QuoteCurrency { get; set; } = string.Empty;

    public List<RatePoint> Points { get; set; } = [];

    public DateOnly DataDate { get; set; }

    public bool IsFromCache { get; set; }

    public bool IsStale { get; set; }

    public bool RefreshFailed { get; set; }
}
