using SQLite;

namespace ExchangeRateLite.Library.Models;

[Table("saved_currency_pair")]
public sealed class SavedCurrencyPair
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }

    [Indexed(Name = "ux_saved_pair", Order = 1, Unique = true)]
    public string BaseCurrency { get; set; } = string.Empty;

    [Indexed(Name = "ux_saved_pair", Order = 2, Unique = true)]
    public string QuoteCurrency { get; set; } = string.Empty;

    [Indexed]
    public int SortOrder { get; set; }

    public DateTime CreatedAt { get; set; }

    [Ignore]
    public string PairText => $"{BaseCurrency} / {QuoteCurrency}";
}
