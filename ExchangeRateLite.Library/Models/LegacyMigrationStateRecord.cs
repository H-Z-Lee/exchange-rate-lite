using SQLite;

namespace ExchangeRateLite.Library.Models;

[Table("legacy_migration_state")]
public sealed class LegacyMigrationStateRecord
{
    [PrimaryKey]
    public string SourceKey { get; set; } = string.Empty;

    public DateTime CompletedAt { get; set; }
}
