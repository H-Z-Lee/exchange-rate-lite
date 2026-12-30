using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace ExchangeRateLite.Converters;

public sealed class BoolToBrushConverter : IValueConverter
{
    private static readonly IBrush Positive = Brush.Parse("#17865E");
    private static readonly IBrush Negative = Brush.Parse("#C44747");
    private static readonly IBrush Neutral = Brush.Parse("#64748B");

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is bool positive
            ? positive ? Positive : Negative
            : Neutral;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
