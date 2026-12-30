namespace ExchangeRateLite.Library.Models;

public sealed class RateDateSnapshot
{
    public DateOnly Date { get; set; }

    public Dictionary<string, decimal> Rates { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
