using System.Globalization;
using ExchangeRateLite.Library.Helpers;
using ExchangeRateLite.Library.Models;
using ExchangeRateLite.Library.Services;
using Moq;

namespace ExchangeRateLite.UnitTest.Services;

public class CalculationServicesTest
{
    private static readonly Currency Usd = new()
    {
        Code = "USD",
        DisplayName = "美元",
        DecimalDigits = 2
    };

    private static readonly Currency Eur = new()
    {
        Code = "EUR",
        DisplayName = "欧元",
        DecimalDigits = 2
    };

    private static readonly Currency Jpy = new()
    {
        Code = "JPY",
        DisplayName = "日元",
        DecimalDigits = 0
    };

    [Fact]
    public void ConversionService_Convert_UsesDecimalWithoutPrematureRounding()
    {
        var service = new ConversionService();
        var result = service.Convert(123.45m, 0.141234m);

        Assert.Equal(17.43533730m, result.Result);
    }

    [Fact]
    public void ConversionService_InvalidArguments_Throw()
    {
        var service = new ConversionService();
        Assert.Throws<ArgumentOutOfRangeException>(() => service.Convert(-1m, 2m));
        Assert.Throws<ArgumentOutOfRangeException>(() => service.Convert(0m, 2m));
        Assert.Throws<ArgumentOutOfRangeException>(() => service.Convert(1m, 0m));
    }

    [Fact]
    public void ConversionService_SameCurrency_UsesOneToOneRate()
    {
        var service = new ConversionService();

        var result = service.Convert(123.45m, 1m);

        Assert.Equal(123.45m, result.Result);
    }

    [Fact]
    public void FormattingHelper_RoundsOnlyForDisplay()
    {
        var previousCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("zh-CN");

            Assert.Equal(
                "1.23",
                FormattingHelper.FormatAmount(1.23456m, null, 2));
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
        }
    }

    [Theory]
    [InlineData("zh-CN", "123456789.123456789")]
    [InlineData("de-DE", "123456789,123456789")]
    public void FormattingHelper_InputFormattingPreservesDecimalPrecision(string culture, string expected)
    {
        var previousCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            const decimal original = 123456789.123456789m;
            var input = FormattingHelper.FormatInputAmount(original);

            Assert.Equal(expected, input);
            Assert.True(FormattingHelper.TryParseAmount(input, out var amount));
            Assert.Equal(original, amount);
            Assert.True(FormattingHelper.TryParseAmount("1.25", out var dotAmount));
            Assert.Equal(1.25m, dotAmount);
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
        }
    }

    [Fact]
    public void ReverseSearch_FindsHitAndNearestDirections()
    {
        var snapshot = new ExchangeRateSnapshot
        {
            BaseCurrency = "CNY",
            Rates = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase)
            {
                ["USD"] = 0.14m,
                ["EUR"] = 0.12m,
                ["JPY"] = 20m
            }
        };
        var service = new ReverseRateSearchService();

        var results = service.Search(snapshot, [Usd, Eur, Jpy], 1m, 20m, 1m);

        Assert.Equal("JPY", results[0].Currency.Code);
        Assert.True(results[0].IsHit);
        Assert.Equal(-1, results.First(p => p.Currency.Code == "USD").Direction);
    }

    [Fact]
    public void ReverseSearch_InvalidTarget_Throws()
    {
        var service = new ReverseRateSearchService();
        var snapshot = new ExchangeRateSnapshot { BaseCurrency = "CNY" };
        Assert.Throws<ArgumentOutOfRangeException>(
            () => service.Search(snapshot, [Usd], 1m, 0m, 1m));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => service.Search(snapshot, [Usd], 0m, 100m, 1m));
    }

    [Fact]
    public void ReverseSearch_OrdersMatchesByRelativeError()
    {
        var snapshot = new ExchangeRateSnapshot
        {
            BaseCurrency = "CNY",
            Rates = new Dictionary<string, decimal>
            {
                ["EUR"] = 0.12m,
                ["USD"] = 0.14m
            },
            RateDates = new Dictionary<string, DateOnly>
            {
                ["EUR"] = new DateOnly(2026, 11, 28),
                ["USD"] = new DateOnly(2026, 11, 27)
            }
        };
        var service = new ReverseRateSearchService();

        var results = service.Search(
            snapshot,
            [Usd, Eur],
            1m,
            0.14m,
            1m);

        Assert.Equal(["USD", "EUR"], results.Select(p => p.Currency.Code));
        Assert.Equal(
            new DateOnly(2026, 11, 27),
            results.Single(p => p.Currency.Code == "USD").DataDate);
    }

    [Fact]
    public void TrendAnalysis_BuildsSummaryFromAvailablePointsOnly()
    {
        var snapshot = new RateRangeSnapshot
        {
            BaseCurrency = "CNY",
            Items =
            [
                Item("2026-11-20", 0.14m),
                Item("2026-11-23", 0.15m),
                Item("2026-11-24", 0.13m)
            ]
        };
        var service = new TrendAnalysisService();

        var series = service.BuildSeries(snapshot, "USD");
        var summary = service.Summarize(series);

        Assert.Equal(3, series.Points.Count);
        Assert.Equal(0.15m, summary!.High);
        Assert.Equal(0.13m, summary.Low);
        Assert.Equal(0.14m, summary.First);
        Assert.Equal(0.13m, summary.Last);
        Assert.Equal(0.14m, summary.Average);
        Assert.True(summary.ChangePercent < 0);
    }

    [Fact]
    public void TrendAnalysis_FewerThanTwoPoints_IsNotAValidTrend()
    {
        var service = new TrendAnalysisService();
        var snapshot = new RateRangeSnapshot
        {
            BaseCurrency = "CNY",
            Items = [Item("2026-11-24", 0.15m)]
        };

        var summary = service.Summarize(
            service.BuildSeries(snapshot, "USD"));

        Assert.Null(summary);
    }

    [Fact]
    public void TrendAnalysis_NormalizesComparisonToHundred()
    {
        var snapshot = new RateRangeSnapshot
        {
            BaseCurrency = "CNY",
            Items =
            [
                Item("2026-11-20", 0.10m),
                Item("2026-11-21", 0.11m)
            ]
        };
        var service = new TrendAnalysisService();

        var series = service.BuildComparisonSeries(snapshot, "USD");

        Assert.Equal(100m, series.Points[0].Value);
        Assert.Equal(110m, series.Points[1].Value);
        Assert.Equal(10m, series.ChangePercent);
    }

    [Fact]
    public void CurrencyStrength_UsesLastTwoAvailableDates()
    {
        var snapshot = new RateRangeSnapshot
        {
            BaseCurrency = "CNY",
            Items =
            [
                new RateDateSnapshot
                {
                    Date = new DateOnly(2026, 11, 20),
                    Rates = new() { ["USD"] = 0.10m, ["EUR"] = 0.12m }
                },
                new RateDateSnapshot
                {
                    Date = new DateOnly(2026, 11, 21),
                    Rates = new() { ["USD"] = 0.11m, ["EUR"] = 0.12m }
                },
                new RateDateSnapshot
                {
                    Date = new DateOnly(2026, 11, 24),
                    Rates = new() { ["USD"] = 0.12m, ["EUR"] = 0.10m }
                }
            ]
        };
        var service = new CurrencyStrengthService();

        var entries = service.Rank(snapshot, [Usd, Eur]);

        Assert.Equal("USD", entries[0].Currency.Code);
        Assert.Equal(9.0909m, Math.Round(entries[0].ChangePercent, 4));
        Assert.Equal("EUR", entries[1].Currency.Code);
    }

    [Fact]
    public void CurrencyStrength_OneDate_ReturnsEmpty()
    {
        var service = new CurrencyStrengthService();
        var snapshot = new RateRangeSnapshot
        {
            BaseCurrency = "CNY",
            Items = [Item("2026-11-24", 0.12m)]
        };

        Assert.Empty(service.Rank(snapshot, [Usd]));
    }

    [Fact]
    public void CurrencyStrength_MixedQuoteDates_OnlyRanksQuotesOnBothLatestValidDates()
    {
        var snapshot = new RateRangeSnapshot
        {
            BaseCurrency = "CNY",
            Items =
            [
                new RateDateSnapshot
                {
                    Date = new DateOnly(2026, 11, 27),
                    Rates = new() { ["USD"] = 0.10m, ["EUR"] = 0.12m }
                },
                new RateDateSnapshot
                {
                    Date = new DateOnly(2026, 11, 28),
                    Rates = new() { ["EUR"] = 0.11m }
                },
                new RateDateSnapshot
                {
                    Date = new DateOnly(2026, 11, 29),
                    Rates = new() { ["USD"] = 0.11m, ["EUR"] = 0.121m }
                },
                new RateDateSnapshot
                {
                    Date = new DateOnly(2026, 11, 30),
                    Rates = new() { ["USD"] = 0m, ["CNY"] = 1m, ["BTC"] = 0.000001m }
                }
            ]
        };
        var service = new CurrencyStrengthService();

        var entries = service.Rank(snapshot, [new Currency { Code = "CNY" }, Usd, Eur]);

        var entry = Assert.Single(entries);
        Assert.Equal("EUR", entry.Currency.Code);
        Assert.Equal(new DateOnly(2026, 11, 28), entry.PreviousDate);
        Assert.Equal(new DateOnly(2026, 11, 29), entry.CurrentDate);
        Assert.Equal(10m, entry.ChangePercent);
    }

    [Fact]
    public void CurrencyCart_ConvertsOriginalCurrencyToSettlementCurrency()
    {
        var service = new CurrencyCartService(
            new Mock<ILocalDatabase>().Object,
            new Mock<IDateTimeProvider>().Object);
        var items = new List<CurrencyCartItem>
        {
            new() { CurrencyCode = "USD", UnitPrice = 10m, Quantity = 2m },
            new() { CurrencyCode = "EUR", UnitPrice = 5m, Quantity = 1m }
        };
        var snapshot = new ExchangeRateSnapshot
        {
            BaseCurrency = "CNY",
            Rates = new Dictionary<string, decimal> { ["USD"] = 0.15m }
        };

        var summary = service.Calculate(items, snapshot, "CNY");

        Assert.Equal(20m / 0.15m, summary.Total);
        Assert.True(summary.HasInvalidItems);
        Assert.False(summary.Lines[1].IsValid);
    }

    [Fact]
    public void CurrencyCart_SameCurrencyUsesOneToOneRate()
    {
        var service = new CurrencyCartService(
            new Mock<ILocalDatabase>().Object,
            new Mock<IDateTimeProvider>().Object);
        var items = new List<CurrencyCartItem>
        {
            new() { CurrencyCode = "CNY", UnitPrice = 25m, Quantity = 2m }
        };
        var snapshot = new ExchangeRateSnapshot { BaseCurrency = "CNY" };

        var summary = service.Calculate(items, snapshot, "CNY");

        Assert.Equal(50m, summary.Total);
        Assert.False(summary.HasInvalidItems);
    }

    [Fact]
    public void CurrencyStrength_IgnoresQuotesOutsideCurrencyCatalog()
    {
        var service = new CurrencyStrengthService();
        var snapshot = new RateRangeSnapshot
        {
            BaseCurrency = "CNY",
            Items =
            [
                new RateDateSnapshot
                {
                    Date = new DateOnly(2026, 11, 20),
                    Rates = new() { ["USD"] = 0.10m, ["BTC"] = 0.000002m }
                },
                new RateDateSnapshot
                {
                    Date = new DateOnly(2026, 11, 21),
                    Rates = new() { ["USD"] = 0.11m, ["BTC"] = 0.000003m }
                }
            ]
        };

        var entries = service.Rank(snapshot, [Usd]);

        Assert.Single(entries);
        Assert.Equal("USD", entries[0].Currency.Code);
    }

    private static RateDateSnapshot Item(string date, decimal usdRate) => new()
    {
        Date = DateOnly.Parse(date),
        Rates = new Dictionary<string, decimal> { ["USD"] = usdRate }
    };
}
