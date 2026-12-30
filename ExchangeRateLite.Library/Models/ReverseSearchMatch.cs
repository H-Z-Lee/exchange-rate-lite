namespace ExchangeRateLite.Library.Models;

public sealed class ReverseSearchMatch
{
    public Currency Currency { get; set; } = new();

    public decimal ActualAmount { get; set; }

    public decimal TargetAmount { get; set; }

    public decimal RelativeError { get; set; }

    public decimal Difference { get; set; }

    public int Direction { get; set; }

    public bool IsHit { get; set; }

    public DateOnly DataDate { get; set; }
}
