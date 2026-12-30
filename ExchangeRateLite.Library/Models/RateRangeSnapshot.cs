namespace ExchangeRateLite.Library.Models;

public sealed class RateRangeSnapshot
{
    public string BaseCurrency { get; set; } = string.Empty;

    public DateOnly StartDate { get; set; }

    public DateOnly EndDate { get; set; }

    public DateTime FetchedAt { get; set; }

    public bool IsFromCache { get; set; }

    public bool IsStale { get; set; }

    public bool RefreshFailed { get; set; }

    public string FallbackReason { get; set; } = string.Empty;

    public List<RateDateSnapshot> Items { get; set; } = [];
}
