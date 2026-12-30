namespace ExchangeRateLite.Library.Models;

public sealed class ExchangeRateSnapshot
{
    public string BaseCurrency { get; set; } = string.Empty;

    public DateOnly DataDate { get; set; }

    public DateTime FetchedAt { get; set; }

    public bool IsFromCache { get; set; }

    public bool IsStale { get; set; }

    public bool RefreshFailed { get; set; }

    public string FallbackReason { get; set; } = string.Empty;

    public Dictionary<string, decimal> Rates { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, DateOnly> RateDates { get; set; } =
        new(StringComparer.OrdinalIgnoreCase);

    public decimal GetRate(string quoteCurrency)
    {
        var quote = (quoteCurrency ?? string.Empty).ToUpperInvariant();
        if (string.Equals(BaseCurrency, quote, StringComparison.OrdinalIgnoreCase))
        {
            return 1m;
        }

        return Rates.TryGetValue(quote, out var rate) ? rate : 0m;
    }

    public DateOnly GetRateDate(string quoteCurrency)
    {
        var quote = (quoteCurrency ?? string.Empty).ToUpperInvariant();
        if (string.Equals(BaseCurrency, quote, StringComparison.OrdinalIgnoreCase))
        {
            return DateOnly.FromDateTime(FetchedAt);
        }

        return RateDates.TryGetValue(quote, out var date) ? date : DataDate;
    }
}
