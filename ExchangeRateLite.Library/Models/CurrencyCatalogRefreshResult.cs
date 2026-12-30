namespace ExchangeRateLite.Library.Models;

public sealed class CurrencyCatalogRefreshResult
{
    public IReadOnlyList<Currency> Currencies { get; init; } = [];

    public bool RefreshFailed { get; init; }

    public string FallbackReason { get; init; } = string.Empty;
}
