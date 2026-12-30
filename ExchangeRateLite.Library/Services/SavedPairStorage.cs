using ExchangeRateLite.Library.Models;

namespace ExchangeRateLite.Library.Services;

public sealed class SavedPairStorage : ISavedPairStorage
{
    private readonly ILocalDatabase _database;
    private readonly IDateTimeProvider _clock;

    public SavedPairStorage(ILocalDatabase database, IDateTimeProvider clock)
    {
        _database = database;
        _clock = clock;
    }

    public async Task<IReadOnlyList<SavedCurrencyPair>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _database.InitializeAsync();
        var connection = await _database.GetConnectionAsync();
        return await connection.Table<SavedCurrencyPair>()
            .OrderBy(p => p.SortOrder)
            .ThenBy(p => p.Id)
            .ToListAsync();
    }

    public async Task<bool> AddAsync(
        CurrencyPair pair,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(pair.BaseCurrency) ||
            string.IsNullOrWhiteSpace(pair.QuoteCurrency))
        {
            throw new ArgumentException("货币对不能为空。", nameof(pair));
        }

        cancellationToken.ThrowIfCancellationRequested();
        await _database.InitializeAsync();
        var connection = await _database.GetConnectionAsync();
        var added = false;
        await connection.RunInTransactionAsync(transaction =>
        {
            var exists = transaction.Table<SavedCurrencyPair>()
                .FirstOrDefault(p =>
                    p.BaseCurrency == pair.BaseCurrency &&
                    p.QuoteCurrency == pair.QuoteCurrency);
            if (exists is not null)
            {
                return;
            }

            var maxOrder = transaction.Table<SavedCurrencyPair>()
                .ToList()
                .Select(p => p.SortOrder)
                .DefaultIfEmpty(0)
                .Max();
            transaction.Insert(new SavedCurrencyPair
            {
                BaseCurrency = pair.BaseCurrency,
                QuoteCurrency = pair.QuoteCurrency,
                SortOrder = maxOrder + 1,
                CreatedAt = _clock.Now
            });
            added = true;
        });
        return added;
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _database.InitializeAsync();
        var connection = await _database.GetConnectionAsync();
        await connection.DeleteAsync<SavedCurrencyPair>(id);
    }

    public async Task<bool> DeleteAsync(
        CurrencyPair pair,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _database.InitializeAsync();
        var connection = await _database.GetConnectionAsync();
        var existing = await connection.Table<SavedCurrencyPair>()
            .FirstOrDefaultAsync(p =>
                p.BaseCurrency == pair.BaseCurrency &&
                p.QuoteCurrency == pair.QuoteCurrency);
        if (existing is null)
        {
            return false;
        }

        return await connection.DeleteAsync(existing) > 0;
    }

    public async Task MoveAsync(
        int id,
        int direction,
        CancellationToken cancellationToken = default)
    {
        if (direction == 0)
        {
            return;
        }

        cancellationToken.ThrowIfCancellationRequested();
        await _database.InitializeAsync();
        var connection = await _database.GetConnectionAsync();
        await connection.RunInTransactionAsync(transaction =>
        {
            var items = transaction.Table<SavedCurrencyPair>()
                .OrderBy(p => p.SortOrder)
                .ThenBy(p => p.Id)
                .ToList();
            var index = items.FindIndex(p => p.Id == id);
            var target = index + Math.Sign(direction);
            if (index < 0 || target < 0 || target >= items.Count)
            {
                return;
            }

            (items[index], items[target]) = (items[target], items[index]);
            for (var i = 0; i < items.Count; i++)
            {
                items[i].SortOrder = i + 1;
                transaction.Update(items[i]);
            }
        });
    }

}
