using SQLite;

namespace ExchangeRateLite.Library.Services;

public interface ILocalDatabase
{
    string DatabasePath { get; }

    Task<SQLiteAsyncConnection> GetConnectionAsync();

    Task InitializeAsync();
}
