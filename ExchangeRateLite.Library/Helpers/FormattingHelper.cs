using System.Globalization;
using ExchangeRateLite.Library.Models;

namespace ExchangeRateLite.Library.Helpers;

public static class FormattingHelper
{
    private const string FullDecimalInputFormat =
        "0.############################";
    // A dot can be a decimal separator or a grouping separator, depending on the locale.
    private const NumberStyles AmountInputStyles =
        NumberStyles.Number & ~NumberStyles.AllowThousands;

    public static bool TryParseAmount(string? value, out decimal amount) =>
        decimal.TryParse(
            value,
            AmountInputStyles,
            CultureInfo.CurrentCulture,
            out amount)
        || decimal.TryParse(
            value,
            AmountInputStyles,
            CultureInfo.InvariantCulture,
            out amount);

    public static string FormatAmount(decimal amount, Currency? currency, int? decimalPlaces = null)
    {
        var digits = decimalPlaces ?? currency?.DecimalDigits ?? 2;
        return amount.ToString($"N{digits}", CultureInfo.CurrentCulture);
    }

    public static string FormatRate(decimal rate)
    {
        var digits = Math.Abs(rate) switch
        {
            >= 1000m => 4,
            >= 1m => 4,
            >= 0.01m => 4,
            _ => 6
        };
        return rate.ToString($"N{digits}", CultureInfo.CurrentCulture);
    }

    public static string FormatInputAmount(decimal amount) =>
        amount.ToString(FullDecimalInputFormat, CultureInfo.CurrentCulture);

    internal static string FormatStoredDecimal(decimal value) =>
        value.ToString(CultureInfo.InvariantCulture);

    internal static decimal ParseStoredDecimal(string value) =>
        decimal.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture);

    public static string FormatPercent(decimal percent)
    {
        var prefix = percent > 0 ? "+" : string.Empty;
        return $"{prefix}{percent.ToString("N2", CultureInfo.CurrentCulture)}%";
    }

    public static string FormatDate(DateOnly date) =>
        date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static string FormatDateTime(DateTime dateTime) =>
        dateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
}
