namespace ExchangeRateLite.Library.Helpers;

public static class AppConstants
{
    public const string AppName = "ExchangeRateLite";
    public const string DefaultBaseCurrency = "CNY";
    public const string FrankfurterBaseUrl = "https://api.frankfurter.dev/v2/";
    public const int HistoryLimit = 200;
    public static readonly TimeSpan CacheLifetime = TimeSpan.FromHours(6);
    public static readonly TimeSpan CacheRetention = TimeSpan.FromDays(30);
    public static readonly TimeSpan HttpTimeout = TimeSpan.FromSeconds(12);
}
