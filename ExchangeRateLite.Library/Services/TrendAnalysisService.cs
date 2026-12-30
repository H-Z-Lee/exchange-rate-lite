using ExchangeRateLite.Library.Models;

namespace ExchangeRateLite.Library.Services;

public sealed class TrendAnalysisService : ITrendAnalysisService
{
    public RateSeries BuildSeries(RateRangeSnapshot snapshot, string quoteCurrency)
    {
        var quote = quoteCurrency.ToUpperInvariant();
        var points = snapshot.Items
            .OrderBy(p => p.Date)
            .Where(p => p.Rates.TryGetValue(quote, out var rate) && rate > 0)
            .Select(p => new RatePoint
            {
                Date = p.Date,
                Value = p.Rates[quote]
            })
            .ToList();

        return new RateSeries
        {
            BaseCurrency = snapshot.BaseCurrency,
            QuoteCurrency = quote,
            Points = points,
            DataDate = points.LastOrDefault()?.Date ?? snapshot.EndDate,
            IsFromCache = snapshot.IsFromCache,
            IsStale = snapshot.IsStale,
            RefreshFailed = snapshot.RefreshFailed
        };
    }

    public TrendSummary? Summarize(RateSeries series)
    {
        if (series.Points.Count < 2)
        {
            return null;
        }

        var highPoint = series.Points.MaxBy(p => p.Value)!;
        var lowPoint = series.Points.MinBy(p => p.Value)!;
        var first = series.Points[0].Value;
        var last = series.Points[^1].Value;
        return new TrendSummary
        {
            First = first,
            Last = last,
            High = highPoint.Value,
            HighDate = highPoint.Date,
            Low = lowPoint.Value,
            LowDate = lowPoint.Date,
            Average = series.Points.Average(p => p.Value),
            ChangePercent = first == 0 ? 0 : (last / first - 1) * 100
        };
    }

    public ComparisonSeries BuildComparisonSeries(
        RateRangeSnapshot snapshot,
        string quoteCurrency)
    {
        var series = BuildSeries(snapshot, quoteCurrency);
        if (series.Points.Count == 0)
        {
            return new ComparisonSeries { QuoteCurrency = quoteCurrency.ToUpperInvariant() };
        }

        var first = series.Points[0].Value;
        var normalized = series.Points.Select(p => new RatePoint
        {
            Date = p.Date,
            Value = first == 0 ? 100m : p.Value / first * 100m
        }).ToList();

        return new ComparisonSeries
        {
            QuoteCurrency = series.QuoteCurrency,
            Points = normalized,
            ChangePercent = first == 0
                ? 0
                : (series.Points[^1].Value / first - 1) * 100
        };
    }
}
