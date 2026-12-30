using ExchangeRateLite.Library.Models;

namespace ExchangeRateLite.Library.Services;

public interface ITrendAnalysisService
{
    RateSeries BuildSeries(RateRangeSnapshot snapshot, string quoteCurrency);

    TrendSummary? Summarize(RateSeries series);

    ComparisonSeries BuildComparisonSeries(
        RateRangeSnapshot snapshot,
        string quoteCurrency);
}
