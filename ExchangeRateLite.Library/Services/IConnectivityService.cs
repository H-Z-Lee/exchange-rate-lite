namespace ExchangeRateLite.Library.Services;

public interface IConnectivityService
{
    Task<bool> IsNetworkAvailableAsync(
        CancellationToken cancellationToken = default);
}
