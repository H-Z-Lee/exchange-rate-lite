namespace ExchangeRateLite.Library.Services;

public interface IAppLogger
{
    Task ErrorAsync(string context, Exception exception);
}
