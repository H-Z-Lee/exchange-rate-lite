using ExchangeRateLite.Library.Models;
using SQLite;

namespace ExchangeRateLite.Library.Services;

public sealed class RateCacheStorage : IRateCacheStorage
{
    private readonly ILocalDatabase _database;

    public RateCacheStorage(ILocalDatabase database)
    {
        _database = database;
    }

    public async Task<RateCacheRecord?> GetAsync(
        string cacheKey,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _database.InitializeAsync();
        var connection = await _database.GetConnectionAsync();
        return await connection.Table<RateCacheRecord>()
            .FirstOrDefaultAsync(p => p.CacheKey == cacheKey);
    }

    public async Task<IReadOnlyList<RateCacheRecord>> FindRangeCandidatesAsync(
        string cacheKeyPrefix,
        DateOnly startDate,
        DateTime retentionCutoff,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _database.InitializeAsync();
        var connection = await _database.GetConnectionAsync();
        return await connection.QueryAsync<RateCacheRecord>(
            """
            SELECT * FROM rate_cache
            WHERE substr(CacheKey, 1, ?) = ? AND DataDate >= ? AND ExpiresAt >= ?
            ORDER BY DataDate DESC, FetchedAt DESC
            """,
            cacheKeyPrefix.Length,
            cacheKeyPrefix,
            startDate.ToDateTime(TimeOnly.MinValue),
            retentionCutoff);
    }

    public async Task SaveAsync(
        RateCacheRecord record,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _database.InitializeAsync();
        var connection = await _database.GetConnectionAsync();
        await connection.InsertOrReplaceAsync(record);
    }

    public async Task<int> CountAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _database.InitializeAsync();
        var connection = await _database.GetConnectionAsync();
        return await connection.Table<RateCacheRecord>().CountAsync();
    }

    public async Task<int> DeleteExpiredBeforeAsync(
        DateTime cutoff,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _database.InitializeAsync();
        var connection = await _database.GetConnectionAsync();
        return await connection.ExecuteAsync(
            "DELETE FROM rate_cache WHERE ExpiresAt < ?",
            cutoff);
    }

    public async Task DeleteAsync(
        string cacheKey,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _database.InitializeAsync();
        var connection = await _database.GetConnectionAsync();
        await connection.DeleteAsync<RateCacheRecord>(cacheKey);
    }

    public async Task ClearAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _database.InitializeAsync();
        var connection = await _database.GetConnectionAsync();
        await connection.DeleteAllAsync<RateCacheRecord>();
    }
}
