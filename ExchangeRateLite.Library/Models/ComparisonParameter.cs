namespace ExchangeRateLite.Library.Models;

public sealed class ComparisonParameter
{
    public string BaseCurrency { get; set; } = "CNY";

    public List<string> QuoteCurrencies { get; set; } = [];

    public int PeriodDays { get; set; } = 30;
}
