namespace ExchangeRateLite.Library.DTOs;

public sealed class RangeRatesResponse
{
    public string Base { get; set; } = string.Empty;

    public List<RateResponseItem> Items { get; set; } = [];
}
