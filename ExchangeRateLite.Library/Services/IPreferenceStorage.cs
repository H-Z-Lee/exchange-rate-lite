using ExchangeRateLite.Library.Models;

namespace ExchangeRateLite.Library.Services;

public interface IPreferenceStorage
{
    Task<AppPreferences> GetPreferencesAsync(
        CancellationToken cancellationToken = default);

    Task SavePreferencesAsync(
        AppPreferences preferences,
        CancellationToken cancellationToken = default);
}
