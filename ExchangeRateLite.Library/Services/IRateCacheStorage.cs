using ExchangeRateLite.Library.Models;

namespace ExchangeRateLite.Library.Services;

public interface IRateCacheStorage
{
    Task<RateCacheRecord?> GetAsync(string cacheKey, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RateCacheRecord>> FindRangeCandidatesAsync(
        string cacheKeyPrefix,
        DateOnly startDate,
        DateTime retentionCutoff,
        CancellationToken cancellationToken = default);

    Task SaveAsync(RateCacheRecord record, CancellationToken cancellationToken = default);

    Task<int> CountAsync(CancellationToken cancellationToken = default);

    Task<int> DeleteExpiredBeforeAsync(
        DateTime cutoff,
        CancellationToken cancellationToken = default);

    Task DeleteAsync(string cacheKey, CancellationToken cancellationToken = default);

    Task ClearAsync(CancellationToken cancellationToken = default);
}
