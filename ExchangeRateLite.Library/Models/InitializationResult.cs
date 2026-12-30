namespace ExchangeRateLite.Library.Models;

public sealed class InitializationResult
{
    public bool Success { get; set; }

    public string Message { get; set; } = string.Empty;

    public string CacheSummary { get; set; } = string.Empty;

    public string WarningMessage { get; set; } = string.Empty;
}
