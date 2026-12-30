using ExchangeRateLite.Library.Models;

namespace ExchangeRateLite.Library.Services;

public interface IConversionHistoryStorage
{
    Task<IReadOnlyList<ConversionRecord>> GetRecentAsync(int take = 200, CancellationToken cancellationToken = default);

    Task AddAsync(ConversionRecord record, CancellationToken cancellationToken = default);

    Task DeleteAsync(int id, CancellationToken cancellationToken = default);

    Task ClearAsync(CancellationToken cancellationToken = default);
}
