namespace ExchangeRateLite.Library.Services;

public interface IMenuNavigationService
{
    void NavigateTo(string view, object? parameter = null);
}

public static class MenuNavigationConstant
{
    public const string ConverterView = nameof(ConverterView);
    public const string RateBoardView = nameof(RateBoardView);
    public const string ReverseSearchView = nameof(ReverseSearchView);
    public const string ComparisonView = nameof(ComparisonView);
    public const string MultiCurrencyCartView = nameof(MultiCurrencyCartView);
    public const string WatchlistView = nameof(WatchlistView);
    public const string HistoryView = nameof(HistoryView);
    public const string SettingsView = nameof(SettingsView);
}
