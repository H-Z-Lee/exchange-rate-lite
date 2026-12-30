using ExchangeRateLite.Library.Helpers;
using ExchangeRateLite.Library.Models;

namespace ExchangeRateLite.Library.Services;

public sealed class ConversionHistoryStorage : IConversionHistoryStorage
{
    private readonly ILocalDatabase _database;

    public ConversionHistoryStorage(ILocalDatabase database)
    {
        _database = database;
    }

    public async Task<IReadOnlyList<ConversionRecord>> GetRecentAsync(
        int take = 200,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _database.InitializeAsync();
        var connection = await _database.GetConnectionAsync();
        return await connection.Table<ConversionRecord>()
            .OrderByDescending(p => p.CreatedAt)
            .ThenByDescending(p => p.Id)
            .Take(Math.Max(1, take))
            .ToListAsync();
    }

    public async Task AddAsync(
        ConversionRecord record,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _database.InitializeAsync();
        var connection = await _database.GetConnectionAsync();
        await connection.RunInTransactionAsync(transaction =>
        {
            transaction.Insert(record);
            var all = transaction.Table<ConversionRecord>()
                .OrderByDescending(p => p.CreatedAt)
                .ThenByDescending(p => p.Id)
                .ToList();
            foreach (var old in all.Skip(AppConstants.HistoryLimit))
            {
                transaction.Delete<ConversionRecord>(old.Id);
            }
        });
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _database.InitializeAsync();
        var connection = await _database.GetConnectionAsync();
        await connection.DeleteAsync<ConversionRecord>(id);
    }

    public async Task ClearAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _database.InitializeAsync();
        var connection = await _database.GetConnectionAsync();
        await connection.DeleteAllAsync<ConversionRecord>();
    }
}
