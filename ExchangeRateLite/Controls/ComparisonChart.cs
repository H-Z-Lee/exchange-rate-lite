using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using ExchangeRateLite.Library.Helpers;
using ExchangeRateLite.Library.Models;

namespace ExchangeRateLite.Controls;

public sealed class ComparisonChart : Control
{
    public static readonly StyledProperty<IReadOnlyList<ComparisonSeries>?> SeriesProperty =
        AvaloniaProperty.Register<ComparisonChart, IReadOnlyList<ComparisonSeries>?>(nameof(Series));

    private static readonly IBrush GridBrush = Brush.Parse("#E8EDF5");
    private static readonly IBrush TextBrush = Brush.Parse("#6B7791");
    private static readonly IBrush GuideBrush = Brush.Parse("#8D99AE");
    private static readonly IBrush TooltipBackground = Brush.Parse("#15213B");
    private static readonly IBrush TooltipText = Brushes.White;
    private static readonly IBrush TooltipMuted = Brush.Parse("#C7D0E1");
    private static readonly IBrush[] Palette =
    [
        Brush.Parse("#315EFB"),
        Brush.Parse("#E28A2B"),
        Brush.Parse("#15A37B")
    ];
    private DateOnly? _hoveredDate;

    static ComparisonChart()
    {
        AffectsRender<ComparisonChart>(SeriesProperty);
    }

    public ComparisonChart()
    {
        ClipToBounds = true;
        PointerMoved += OnPointerMoved;
        PointerExited += OnPointerExited;
    }

    public IReadOnlyList<ComparisonSeries>? Series
    {
        get => GetValue(SeriesProperty);
        set => SetValue(SeriesProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var series = Series?.Where(p => p.Points.Count > 0).ToList() ?? [];
        const double left = 46;
        const double right = 16;
        const double top = 24;
        const double bottom = 30;
        var width = Bounds.Width;
        var height = Bounds.Height;
        var chartWidth = Math.Max(1, width - left - right);
        var chartHeight = Math.Max(1, height - top - bottom);
        var chartRight = width - right;
        var gridPen = new Pen(GridBrush, 1);
        for (var i = 0; i <= 4; i++)
        {
            var y = top + chartHeight * i / 4;
            context.DrawLine(gridPen, new Point(left, y), new Point(chartRight, y));
        }

        if (series.Count == 0)
        {
            DrawText(context, "选择两个以上币种后查看对比", new Point(left, top + chartHeight / 2), TextBrush, 13);
            return;
        }

        var allPoints = series.SelectMany(p => p.Points).ToList();
        var min = allPoints.Min(p => p.Value);
        var max = allPoints.Max(p => p.Value);
        if (min == max)
        {
            min -= 1;
            max += 1;
        }

        var firstDate = allPoints.Min(p => p.Date);
        var lastDate = allPoints.Max(p => p.Date);
        var dateSpan = lastDate.DayNumber - firstDate.DayNumber;

        Point Project(DateOnly date, decimal value)
        {
            var x = dateSpan == 0
                ? left + chartWidth / 2
                : left + chartWidth * (date.DayNumber - firstDate.DayNumber) / dateSpan;
            var normalized = (double)((value - min) / (max - min));
            return new Point(x, top + chartHeight * (1 - normalized));
        }

        for (var seriesIndex = 0; seriesIndex < series.Count; seriesIndex++)
        {
            var item = series[seriesIndex];
            var color = Palette[seriesIndex % Palette.Length];

            var pen = new Pen(color, 2.3);
            for (var i = 1; i < item.Points.Count; i++)
            {
                context.DrawLine(
                    pen,
                    Project(item.Points[i - 1].Date, item.Points[i - 1].Value),
                    Project(item.Points[i].Date, item.Points[i].Value));
            }

            var legendX = left + seriesIndex * 105;
            context.DrawRectangle(color, null, new Rect(legendX, 3, 18, 3));
            DrawText(
                context,
                item.QuoteCurrency,
                new Point(legendX + 22, 4),
                TextBrush,
                10);
        }

        DrawText(context, max.ToString("N1", CultureInfo.CurrentCulture), new Point(2, top - 7), TextBrush, 10);
        DrawText(context, min.ToString("N1", CultureInfo.CurrentCulture), new Point(2, top + chartHeight - 7), TextBrush, 10);
        DrawText(
            context,
            firstDate.ToString("MM-dd", CultureInfo.InvariantCulture),
            new Point(left, height - 19),
            TextBrush,
            10);
        DrawText(
            context,
            lastDate.ToString("MM-dd", CultureInfo.InvariantCulture),
            new Point(width - right - 30, height - 19),
            TextBrush,
            10);

        if (_hoveredDate is not { } hoveredDate ||
            hoveredDate < firstDate ||
            hoveredDate > lastDate)
        {
            return;
        }

        var guideX = left + chartWidth * (hoveredDate.DayNumber - firstDate.DayNumber) / Math.Max(1, dateSpan);
        context.DrawLine(
            new Pen(GuideBrush, 1),
            new Point(guideX, top),
            new Point(guideX, top + chartHeight));

        var hoveredValues = series
            .Select(item => new
            {
                item.QuoteCurrency,
                Point = item.Points.FirstOrDefault(p => p.Date == hoveredDate)
            })
            .ToList();
        var hoveredY = new List<double>();
        for (var seriesIndex = 0; seriesIndex < hoveredValues.Count; seriesIndex++)
        {
            var value = hoveredValues[seriesIndex];
            if (value.Point is null)
            {
                continue;
            }

            var projected = Project(value.Point.Date, value.Point.Value);
            hoveredY.Add(projected.Y);
            context.DrawEllipse(
                Palette[seriesIndex % Palette.Length],
                new Pen(Brushes.White, 1.5),
                projected,
                4.5,
                4.5);
        }

        const double tooltipWidth = 236;
        var tooltipHeight = 40 + hoveredValues.Count * 20;
        var tooltipX = guideX + 14;
        if (tooltipX + tooltipWidth > chartRight)
        {
            tooltipX = guideX - tooltipWidth - 14;
        }

        tooltipX = Math.Clamp(
            tooltipX,
            left,
            Math.Max(left, chartRight - tooltipWidth));
        var averageY = hoveredY.Count == 0
            ? top + chartHeight / 2
            : hoveredY.Average();
        var tooltipY = Math.Clamp(
            averageY - tooltipHeight / 2,
            top,
            Math.Max(top, height - bottom - tooltipHeight));

        context.DrawRectangle(
            TooltipBackground,
            null,
            new Rect(tooltipX, tooltipY, tooltipWidth, tooltipHeight),
            8,
            8);
        DrawText(
            context,
            $"{FormattingHelper.FormatDate(hoveredDate)} · 指数 100 = 起点",
            new Point(tooltipX + 12, tooltipY + 9),
            TooltipMuted,
            10);

        for (var seriesIndex = 0; seriesIndex < hoveredValues.Count; seriesIndex++)
        {
            var value = hoveredValues[seriesIndex];
            var rowY = tooltipY + 31 + seriesIndex * 20;
            context.DrawRectangle(
                Palette[seriesIndex % Palette.Length],
                null,
                new Rect(tooltipX + 12, rowY + 5, 8, 8),
                2,
                2);
            DrawText(
                context,
                value.QuoteCurrency,
                new Point(tooltipX + 28, rowY),
                TooltipText,
                11);

            var valueText = value.Point is null
                ? "—"
                : value.Point.Value.ToString("N2", CultureInfo.CurrentCulture);
            var changeText = value.Point is null
                ? string.Empty
                : FormattingHelper.FormatPercent(value.Point.Value - 100m);
            DrawText(
                context,
                valueText,
                new Point(tooltipX + 82, rowY),
                TooltipText,
                11);
            DrawText(
                context,
                changeText,
                new Point(tooltipX + 158, rowY),
                TooltipMuted,
                11);
        }
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        var series = Series?.Where(p => p.Points.Count > 0).ToList() ?? [];
        var dates = series
            .SelectMany(p => p.Points)
            .Select(p => p.Date)
            .Distinct()
            .Order()
            .ToList();
        if (dates.Count == 0 || Bounds.Width <= 62)
        {
            return;
        }

        const double left = 46;
        const double right = 16;
        var chartWidth = Math.Max(1, Bounds.Width - left - right);
        var position = e.GetPosition(this);
        var relative = Math.Clamp((position.X - left) / chartWidth, 0, 1);
        var firstDay = dates[0].DayNumber;
        var targetDay = firstDay + relative * (dates[^1].DayNumber - firstDay);
        _hoveredDate = dates.MinBy(date => Math.Abs(date.DayNumber - targetDay));
        InvalidateVisual();
    }

    private void OnPointerExited(object? sender, PointerEventArgs e)
    {
        _hoveredDate = null;
        InvalidateVisual();
    }

    private static void DrawText(
        DrawingContext context,
        string text,
        Point origin,
        IBrush brush,
        double size)
    {
        var formatted = new FormattedText(
            text,
            CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            Typeface.Default,
            size,
            brush);
        context.DrawText(formatted, origin);
    }
}
