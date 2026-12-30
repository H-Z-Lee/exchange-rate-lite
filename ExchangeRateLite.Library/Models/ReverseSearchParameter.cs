namespace ExchangeRateLite.Library.Models;

public sealed class ReverseSearchParameter
{
    public string BaseCurrency { get; set; } = "CNY";

    public decimal BaseAmount { get; set; } = 1m;

    public decimal TargetAmount { get; set; } = 100m;
}
