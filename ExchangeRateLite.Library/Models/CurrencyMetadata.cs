using SQLite;

namespace ExchangeRateLite.Library.Models;

[Table("currency_metadata")]
public sealed class CurrencyMetadata
{
    [PrimaryKey]
    public string Code { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string EnglishName { get; set; } = string.Empty;

    public string Symbol { get; set; } = string.Empty;

    public int DecimalDigits { get; set; } = 2;
}
