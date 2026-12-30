namespace ExchangeRateLite.Library.Models;

public sealed class RatePoint
{
    public DateOnly Date { get; set; }

    public decimal Value { get; set; }
}
