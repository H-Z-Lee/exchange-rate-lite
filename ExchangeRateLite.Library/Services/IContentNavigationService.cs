namespace ExchangeRateLite.Library.Services;

public interface IContentNavigationService
{
    void NavigateTo(string view, object? parameter = null);
}

public static class ContentNavigationConstant
{
    public const string CurrencyDetailView = nameof(CurrencyDetailView);
    public const string ComparisonView = nameof(ComparisonView);
}
