using ExchangeRateLite.Library.Models;

namespace ExchangeRateLite.Library.Services;

public interface IUserDataMigrationService
{
    Task<MigrationReport> MigrateAsync(
        CancellationToken cancellationToken = default);
}
