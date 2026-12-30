using System.Net.NetworkInformation;

namespace ExchangeRateLite.Library.Services;

public sealed class ConnectivityService : IConnectivityService
{
    private readonly HttpClient _httpClient;

    public ConnectivityService(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<bool> IsNetworkAvailableAsync(
        CancellationToken cancellationToken = default)
    {
        if (!NetworkInterface.GetIsNetworkAvailable())
        {
            return false;
        }

        try
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Head,
                "currencies");
            using var response = await _httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (HttpRequestException)
        {
            return false;
        }
        catch (TaskCanceledException)
        {
            return false;
        }
    }
}
