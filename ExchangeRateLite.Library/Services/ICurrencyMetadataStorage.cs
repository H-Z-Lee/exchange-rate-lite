using ExchangeRateLite.Library.Models;

namespace ExchangeRateLite.Library.Services;

public interface ICurrencyMetadataStorage
{
    Task<IReadOnlyList<CurrencyMetadata>> GetAllAsync(CancellationToken cancellationToken = default);

    Task SaveAllAsync(IReadOnlyList<CurrencyMetadata> currencies, CancellationToken cancellationToken = default);
}
