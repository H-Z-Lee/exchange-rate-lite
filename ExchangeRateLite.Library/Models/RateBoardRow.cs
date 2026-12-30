namespace ExchangeRateLite.Library.Models;

public sealed class RateBoardRow
{
    public Currency Currency { get; set; } = new();

    public decimal Rate { get; set; }

    public string RateText { get; set; } = string.Empty;

    public string DataDateText { get; set; } = string.Empty;
}
