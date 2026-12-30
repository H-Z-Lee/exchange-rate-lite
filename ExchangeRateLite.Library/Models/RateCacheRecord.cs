using SQLite;

namespace ExchangeRateLite.Library.Models;

[Table("rate_cache")]
public sealed class RateCacheRecord
{
    [PrimaryKey]
    public string CacheKey { get; set; } = string.Empty;

    public string Payload { get; set; } = string.Empty;

    public DateTime DataDate { get; set; }

    public DateTime FetchedAt { get; set; }

    public DateTime ExpiresAt { get; set; }
}
