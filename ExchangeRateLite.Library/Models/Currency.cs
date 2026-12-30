namespace ExchangeRateLite.Library.Models;

public sealed class Currency
{
    public string Code { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string EnglishName { get; set; } = string.Empty;

    public string Symbol { get; set; } = string.Empty;

    public int DecimalDigits { get; set; } = 2;

    public bool IsKnown { get; set; }

    public string Label => string.IsNullOrWhiteSpace(DisplayName)
        ? Code
        : $"{Code} · {DisplayName}";

    public override string ToString() => Label;
}
