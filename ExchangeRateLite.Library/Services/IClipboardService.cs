namespace ExchangeRateLite.Library.Services;

public interface IClipboardService
{
    Task<bool> SetTextAsync(string text);
}
