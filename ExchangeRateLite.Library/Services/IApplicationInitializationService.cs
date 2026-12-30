using ExchangeRateLite.Library.Models;

namespace ExchangeRateLite.Library.Services;

public interface IApplicationInitializationService
{
    Task<InitializationResult> InitializeAsync(
        Action<string>? reportProgress = null,
        CancellationToken cancellationToken = default);
}
