using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using ExchangeRateLite.Library.Helpers;
using ExchangeRateLite.Library.Models;

namespace ExchangeRateLite.Controls;

public sealed class RateLineChart : Control
{
    public static readonly StyledProperty<IReadOnlyList<RatePoint>?> PointsProperty =
        AvaloniaProperty.Register<RateLineChart, IReadOnlyList<RatePoint>?>(nameof(Points));

    private static readonly IBrush GridBrush = Brush.Parse("#E8EDF5");
    private static readonly IBrush AccentBrush = Brush.Parse("#315EFB");
    private static readonly IBrush TextBrush = Brush.Parse("#6B7791");
    private static readonly IBrush TooltipBackground = Brush.Parse("#15213B");
    private static readonly IBrush TooltipText = Brushes.White;
    private int? _hoveredIndex;

    static RateLineChart()
    {
        AffectsRender<RateLineChart>(PointsProperty);
    }

    public RateLineChart()
    {
        ClipToBounds = true;
        PointerMoved += OnPointerMoved;
        PointerExited += OnPointerExited;
    }

    public IReadOnlyList<RatePoint>? Points
    {
        get => GetValue(PointsProperty);
        set => SetValue(PointsProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var points = Points?.OrderBy(p => p.Date).ToList() ?? [];
        var width = Bounds.Width;
        var height = Bounds.Height;
        const double left = 46;
        const double right = 16;
        const double top = 18;
        const double bottom = 28;
        var chartWidth = Math.Max(1, width - left - right);
        var chartHeight = Math.Max(1, height - top - bottom);
        var gridPen = new Pen(GridBrush, 1);

        for (var i = 0; i <= 4; i++)
        {
            var y = top + chartHeight * i / 4;
            context.DrawLine(gridPen, new Point(left, y), new Point(width - right, y));
        }

        if (points.Count < 2)
        {
            DrawText(
                context,
                "数据不足：至少需要两个有效数据点",
                new Point(left, top + chartHeight / 2),
                TextBrush,
                13);
            return;
        }

        var min = points.Min(p => p.Value);
        var max = points.Max(p => p.Value);
        if (min == max)
        {
            min -= 0.01m;
            max += 0.01m;
        }

        var firstDate = points[0].Date;
        var lastDate = points[^1].Date;
        var dateSpan = lastDate.DayNumber - firstDate.DayNumber;

        Point Project(RatePoint point)
        {
            var x = dateSpan == 0
                ? left + chartWidth / 2
                : left + chartWidth * (point.Date.DayNumber - firstDate.DayNumber) / dateSpan;
            var normalized = (double)((point.Value - min) / (max - min));
            var y = top + chartHeight * (1 - normalized);
            return new Point(x, y);
        }

        DrawText(context, FormattingHelper.FormatRate(max), new Point(2, top - 7), TextBrush, 10);
        DrawText(context, FormattingHelper.FormatRate(min), new Point(2, top + chartHeight - 7), TextBrush, 10);
        DrawText(
            context,
            points[0].Date.ToString("MM-dd", CultureInfo.InvariantCulture),
            new Point(left, height - 19),
            TextBrush,
            10);
        DrawText(
            context,
            points[^1].Date.ToString("MM-dd", CultureInfo.InvariantCulture),
            new Point(width - right - 30, height - 19),
            TextBrush,
            10);

        var linePen = new Pen(AccentBrush, 2.4);
        for (var i = 1; i < points.Count; i++)
        {
            context.DrawLine(
                linePen,
                Project(points[i - 1]),
                Project(points[i]));
        }

        foreach (var point in points)
        {
            context.DrawEllipse(
                AccentBrush,
                null,
                Project(point),
                2.5,
                2.5);
        }

        if (_hoveredIndex is { } hovered && hovered >= 0 && hovered < points.Count)
        {
            var projected = Project(points[hovered]);
            context.DrawLine(
                new Pen(AccentBrush, 1),
                new Point(projected.X, top),
                new Point(projected.X, top + chartHeight));
            var tooltip =
                $"{FormattingHelper.FormatDate(points[hovered].Date)}  {FormattingHelper.FormatRate(points[hovered].Value)}";
            var tooltipX = Math.Clamp(projected.X - 70, left, Math.Max(left, width - 160));
            var tooltipY = Math.Max(2, projected.Y - 38);
            context.DrawRectangle(
                TooltipBackground,
                null,
                new Rect(tooltipX, tooltipY, 150, 27));
            DrawText(
                context,
                tooltip,
                new Point(tooltipX + 8, tooltipY + 6),
                TooltipText,
                11);
        }
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        var points = Points?.OrderBy(p => p.Date).ToList();
        if (points is null || points.Count == 0 || Bounds.Width <= 62)
        {
            return;
        }

        var position = e.GetPosition(this);
        var relative = Math.Clamp(
            (position.X - 46) / Math.Max(1, Bounds.Width - 62),
            0,
            1);
        var firstDay = points[0].Date.DayNumber;
        var lastDay = points[^1].Date.DayNumber;
        var targetDay = firstDay + relative * (lastDay - firstDay);
        _hoveredIndex = points
            .Select((point, index) => (point, index))
            .MinBy(p => Math.Abs(p.point.Date.DayNumber - targetDay))
            .index;
        InvalidateVisual();
    }

    private void OnPointerExited(object? sender, PointerEventArgs e)
    {
        _hoveredIndex = null;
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
