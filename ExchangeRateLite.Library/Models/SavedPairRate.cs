namespace ExchangeRateLite.Library.Models;

public sealed class SavedPairRate
{
    public SavedCurrencyPair Pair { get; set; } = new();

    public string RateText { get; set; } = string.Empty;

    public string DataDateText { get; set; } = string.Empty;
}
