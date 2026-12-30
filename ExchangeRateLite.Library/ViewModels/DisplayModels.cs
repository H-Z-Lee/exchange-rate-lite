using ExchangeRateLite.Library.Helpers;
using ExchangeRateLite.Library.Models;

namespace ExchangeRateLite.Library.ViewModels;

public sealed class ToleranceOption
{
    public decimal Value { get; init; }

    public string Label { get; init; } = string.Empty;
}

public sealed class ReverseSearchResultRow
{
    public required ReverseSearchMatch Match { get; init; }

    public string CurrencyLabel => Match.Currency.Label;

    public string ActualText { get; init; } = string.Empty;

    public string ErrorText { get; init; } = string.Empty;

    public string DifferenceText { get; init; } = string.Empty;

    public string DirectionText { get; init; } = string.Empty;

    public string BadgeText { get; init; } = string.Empty;

    public string DataDateText { get; init; } = string.Empty;
}

public sealed class StrengthRow
{
    public required StrengthEntry Entry { get; init; }

    public string CurrencyLabel => Entry.Currency.Label;

    public string ChangeText { get; init; } = string.Empty;

    public string RateText { get; init; } = string.Empty;

    public string DateText { get; init; } = string.Empty;
}

public sealed class ComparisonSummaryRow
{
    public string CurrencyCode { get; init; } = string.Empty;

    public string ChangeText { get; init; } = string.Empty;

    public string HighText { get; init; } = string.Empty;

    public string LowText { get; init; } = string.Empty;

    public bool IsPositive { get; init; }
}

public sealed class CartLineRow
{
    public required CurrencyCartLine Line { get; init; }

    public string Label => string.IsNullOrWhiteSpace(Line.Item.Label)
        ? "未命名项目"
        : Line.Item.Label;

    public string CurrencyCode => Line.Item.CurrencyCode;

    public string UnitPriceText { get; init; } = string.Empty;

    public string QuantityText { get; init; } = string.Empty;

    public string OriginalText { get; init; } = string.Empty;

    public string SettlementText { get; init; } = string.Empty;

    public bool IsValid => Line.IsValid;

    public string StatusText => Line.StatusText;
}

public sealed class HistoryRow
{
    public required ConversionRecord Record { get; init; }

    public string PairText => $"{Record.BaseCurrency} / {Record.QuoteCurrency}";

    public string CreatedAtText =>
        FormattingHelper.FormatDateTime(Record.CreatedAt);

    public string AmountText { get; init; } = string.Empty;

    public string RateText =>
        $"1 {Record.BaseCurrency} ≈ {FormattingHelper.FormatRate(Record.Rate)} {Record.QuoteCurrency}";

    public string ResultText { get; init; } = string.Empty;
}
