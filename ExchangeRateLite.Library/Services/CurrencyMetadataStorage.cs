using ExchangeRateLite.Library.Models;

namespace ExchangeRateLite.Library.Services;

public sealed class CurrencyMetadataStorage : ICurrencyMetadataStorage
{
    private readonly ILocalDatabase _database;

    public CurrencyMetadataStorage(ILocalDatabase database)
    {
        _database = database;
    }

    public async Task<IReadOnlyList<CurrencyMetadata>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _database.InitializeAsync();
        var connection = await _database.GetConnectionAsync();
        return await connection.Table<CurrencyMetadata>()
            .OrderBy(p => p.Code)
            .ToListAsync();
    }

    public async Task SaveAllAsync(
        IReadOnlyList<CurrencyMetadata> currencies,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _database.InitializeAsync();
        var connection = await _database.GetConnectionAsync();
        await connection.RunInTransactionAsync(transaction =>
        {
            transaction.DeleteAll<CurrencyMetadata>();
            foreach (var currency in currencies)
            {
                transaction.Insert(currency);
            }
        });
    }
}
