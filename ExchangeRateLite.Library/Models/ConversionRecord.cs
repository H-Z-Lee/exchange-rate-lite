using ExchangeRateLite.Library.Helpers;
using SQLite;

namespace ExchangeRateLite.Library.Models;

[Table("conversion_history")]
public sealed class ConversionRecord
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }

    public string BaseCurrency { get; set; } = string.Empty;

    public string QuoteCurrency { get; set; } = string.Empty;

    [Ignore]
    public decimal Amount { get; set; }

    [Ignore]
    public decimal Rate { get; set; }

    [Ignore]
    public decimal Result { get; set; }

    [Column(nameof(Amount))]
    public string StoredAmount
    {
        get => FormattingHelper.FormatStoredDecimal(Amount);
        set => Amount = FormattingHelper.ParseStoredDecimal(value);
    }

    [Column(nameof(Rate))]
    public string StoredRate
    {
        get => FormattingHelper.FormatStoredDecimal(Rate);
        set => Rate = FormattingHelper.ParseStoredDecimal(value);
    }

    [Column(nameof(Result))]
    public string StoredResult
    {
        get => FormattingHelper.FormatStoredDecimal(Result);
        set => Result = FormattingHelper.ParseStoredDecimal(value);
    }

    [Indexed]
    public DateTime CreatedAt { get; set; }
}
