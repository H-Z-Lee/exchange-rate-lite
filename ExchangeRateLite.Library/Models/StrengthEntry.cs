namespace ExchangeRateLite.Library.Models;

public sealed class StrengthEntry
{
    public Currency Currency { get; set; } = new();

    public decimal CurrentRate { get; set; }

    public decimal PreviousRate { get; set; }

    public decimal ChangePercent { get; set; }

    public DateOnly CurrentDate { get; set; }

    public DateOnly PreviousDate { get; set; }
}
