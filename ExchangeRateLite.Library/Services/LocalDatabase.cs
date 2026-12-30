using ExchangeRateLite.Library.Models;
using SQLite;

namespace ExchangeRateLite.Library.Services;

public sealed class LocalDatabase : ILocalDatabase
{
    private const string DatabaseFileName = "exchange-rate-lite.db3";
    private const int CurrentSchemaVersion = 3;
    private readonly SemaphoreSlim _initializationLock = new(1, 1);
    private readonly IAppPathProvider _paths;
    private SQLiteAsyncConnection? _connection;
    private string? _databasePath;
    private bool _initialized;

    public LocalDatabase(IAppPathProvider paths)
    {
        _paths = paths;
    }

    public string DatabasePath =>
        _databasePath
        ?? throw new InvalidOperationException("本地数据库尚未初始化。");

    public Task<SQLiteAsyncConnection> GetConnectionAsync() =>
        Task.FromResult(GetOrCreateConnection());

    public async Task InitializeAsync()
    {
        if (_initialized)
        {
            return;
        }

        await _initializationLock.WaitAsync();
        try
        {
            if (_initialized)
            {
                return;
            }

            var connection = GetOrCreateConnection();
            await connection.CreateTableAsync<RateCacheRecord>();
            await connection.CreateTableAsync<CurrencyMetadata>();
            await connection.CreateTableAsync<SavedCurrencyPair>();
            await connection.CreateTableAsync<LegacyMigrationStateRecord>();
            await connection.RunInTransactionAsync(ApplyMigration);
            await connection.CreateTableAsync<ConversionRecord>();
            await connection.CreateTableAsync<CurrencyCartItem>();

            _initialized = true;
        }
        finally
        {
            _initializationLock.Release();
        }
    }

    private SQLiteAsyncConnection GetOrCreateConnection()
    {
        if (_connection is not null)
        {
            return _connection;
        }

        _databasePath = Path.GetFullPath(
            _paths.GetLocalFilePath(DatabaseFileName));
        _connection = new SQLiteAsyncConnection(
            _databasePath,
            SQLiteOpenFlags.ReadWrite |
            SQLiteOpenFlags.Create |
            SQLiteOpenFlags.FullMutex);
        return _connection;
    }

    private static void ApplyMigration(SQLiteConnection connection)
    {
        var schemaVersion = connection.ExecuteScalar<int>("PRAGMA user_version");
        if (schemaVersion >= CurrentSchemaVersion)
        {
            return;
        }

        if (schemaVersion < 2)
        {
            connection.Execute(
                "DROP INDEX IF EXISTS ix_conversion_history_created_at");
            connection.Execute(
                "DROP INDEX IF EXISTS ix_saved_pair_sort_order");
            connection.Execute(
                "DROP INDEX IF EXISTS ix_cart_item_sort_order");
        }

        RebuildDecimalTable<ConversionRecord>(
            connection,
            "Id, BaseCurrency, QuoteCurrency, Amount, Rate, Result, CreatedAt");
        RebuildDecimalTable<CurrencyCartItem>(
            connection,
            "Id, Label, CurrencyCode, UnitPrice, Quantity, SortOrder, CreatedAt");
        connection.Execute($"PRAGMA user_version = {CurrentSchemaVersion}");
    }

    private static void RebuildDecimalTable<T>(SQLiteConnection connection, string columns)
    {
        var table = connection.GetMapping<T>().TableName;
        if (connection.GetTableInfo(table).Count == 0)
        {
            return;
        }

        // SQLite converts the old numbers to text using the replacement columns' affinity.
        var oldTable = $"{table}_v2";
        connection.Execute($"ALTER TABLE {table} RENAME TO {oldTable}");
        connection.CreateTable<T>();
        connection.Execute($"INSERT INTO {table} ({columns}) SELECT {columns} FROM {oldTable}");
        connection.Execute($"DROP TABLE {oldTable}");
    }
}
