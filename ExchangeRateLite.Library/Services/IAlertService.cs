namespace ExchangeRateLite.Library.Services;

public interface IAlertService
{
    Task<bool> ConfirmAsync(string title, string message);
}
