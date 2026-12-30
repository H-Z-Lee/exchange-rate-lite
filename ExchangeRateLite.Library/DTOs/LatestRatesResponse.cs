using System.Text.Json.Serialization;

namespace ExchangeRateLite.Library.DTOs;

public sealed class RateResponseItem
{
    [JsonPropertyName("date")]
    public string Date { get; set; } = string.Empty;

    [JsonPropertyName("base")]
    public string Base { get; set; } = string.Empty;

    [JsonPropertyName("quote")]
    public string Quote { get; set; } = string.Empty;

    [JsonPropertyName("rate")]
    public decimal Rate { get; set; }
}

public sealed class LatestRatesResponse
{
    public string Base { get; set; } = string.Empty;

    public Dictionary<string, decimal> Rates { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, string> RateDates { get; set; } =
        new(StringComparer.OrdinalIgnoreCase);
}
