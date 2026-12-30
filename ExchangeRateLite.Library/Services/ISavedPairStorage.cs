using ExchangeRateLite.Library.Models;

namespace ExchangeRateLite.Library.Services;

public interface ISavedPairStorage
{
    Task<IReadOnlyList<SavedCurrencyPair>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<bool> AddAsync(CurrencyPair pair, CancellationToken cancellationToken = default);

    Task DeleteAsync(int id, CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(
        CurrencyPair pair,
        CancellationToken cancellationToken = default);

    Task MoveAsync(int id, int direction, CancellationToken cancellationToken = default);
}
