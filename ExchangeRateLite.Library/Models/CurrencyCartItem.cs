using ExchangeRateLite.Library.Helpers;
using SQLite;

namespace ExchangeRateLite.Library.Models;

[Table("currency_cart_item")]
public sealed class CurrencyCartItem
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }

    public string Label { get; set; } = string.Empty;

    public string CurrencyCode { get; set; } = string.Empty;

    [Ignore]
    public decimal UnitPrice { get; set; }

    [Ignore]
    public decimal Quantity { get; set; } = 1m;

    [Column(nameof(UnitPrice))]
    public string StoredUnitPrice
    {
        get => FormattingHelper.FormatStoredDecimal(UnitPrice);
        set => UnitPrice = FormattingHelper.ParseStoredDecimal(value);
    }

    [Column(nameof(Quantity))]
    public string StoredQuantity
    {
        get => FormattingHelper.FormatStoredDecimal(Quantity);
        set => Quantity = FormattingHelper.ParseStoredDecimal(value);
    }

    [Indexed]
    public int SortOrder { get; set; }

    public DateTime CreatedAt { get; set; }
}
