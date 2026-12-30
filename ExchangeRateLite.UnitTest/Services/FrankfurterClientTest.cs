using System.Net;
using ExchangeRateLite.Library.Services;

namespace ExchangeRateLite.UnitTest.Services;

public sealed class FrankfurterClientTest
{
    [Fact]
    public async Task GetCurrencies_FiltersNonCurrenciesAndDuplicateCodes()
    {
        using var handler = new StubHandler(_ => JsonResponse("""
            [
              {"iso_code":"USD","name":"US Dollar","type":"currency"},
              {"iso_code":"USD","name":"Duplicate","type":"currency"},
              {"iso_code":"XAU","name":"Gold","type":"metal"},
              {"iso_code":"","name":"Missing code","type":"currency"},
              {"iso_code":"EUR","name":"Euro","type":"currency"}
            ]
            """));
        using var http = CreateHttpClient(handler);

        var currencies = await new FrankfurterClient(http).GetCurrenciesAsync(default);

        Assert.Equal("/v2/currencies", handler.Requests.Single().PathAndQuery);
        Assert.Equal(2, currencies.Count);
        Assert.Equal("US Dollar", currencies["USD"].Name);
        Assert.Equal("Euro", currencies["EUR"].Name);
        Assert.False(currencies.ContainsKey("XAU"));
    }

    [Fact]
    public async Task GetLatest_UsesNewestObservationForEachQuote()
    {
        using var handler = new StubHandler(_ => JsonResponse("""
            [
              {"date":"2026-12-24","base":"CNY","quote":"USD","rate":0.14},
              {"date":"2026-12-25","base":"CNY","quote":"USD","rate":0.15},
              {"date":"2026-12-23","base":"CNY","quote":"EUR","rate":0.13}
            ]
            """));
        using var http = CreateHttpClient(handler);

        var result = await new FrankfurterClient(http).GetLatestAsync("cny", default);

        Assert.Equal("/v2/rates?base=CNY", handler.Requests.Single().PathAndQuery);
        Assert.Equal("CNY", result.Base);
        Assert.Equal(0.15m, result.Rates["USD"]);
        Assert.Equal("2026-12-25", result.RateDates["USD"]);
        Assert.Equal(0.13m, result.Rates["EUR"]);
        Assert.Equal("2026-12-23", result.RateDates["EUR"]);
    }

    [Fact]
    public async Task GetRange_SendsDatesAndQuotesAndPreservesReturnedDates()
    {
        using var handler = new StubHandler(_ => JsonResponse("""
            [
              {"date":"2026-12-23","base":"CNY","quote":"USD","rate":0.14},
              {"date":"2026-12-25","base":"CNY","quote":"USD","rate":0.15}
            ]
            """));
        using var http = CreateHttpClient(handler);

        var result = await new FrankfurterClient(http).GetRangeAsync(
            "cny", new DateOnly(2026, 12, 23), new DateOnly(2026, 12, 25),
            ["usd", "eur"], default);

        var request = handler.Requests.Single();
        Assert.Equal("/v2/rates", request.AbsolutePath);
        Assert.Contains("base=CNY", request.Query);
        Assert.Contains("from=2026-12-23", request.Query);
        Assert.Contains("to=2026-12-25", request.Query);
        Assert.Contains("quotes=USD%2CEUR", request.AbsoluteUri);
        Assert.Equal("CNY", result.Base);
        Assert.Equal(["2026-12-23", "2026-12-25"], result.Items.Select(p => p.Date));
    }

    [Fact]
    public async Task GetLatest_EmptyResponseReportsMissingRates()
    {
        using var handler = new StubHandler(_ => JsonResponse("[]"));
        using var http = CreateHttpClient(handler);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => new FrankfurterClient(http).GetLatestAsync("CNY", default));

        Assert.Contains("为空", error.Message);
    }

    private static HttpClient CreateHttpClient(HttpMessageHandler handler) => new(handler)
    {
        BaseAddress = new Uri("https://example.test/v2/")
    };

    private static HttpResponseMessage JsonResponse(string json) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(json)
    };

    private sealed class StubHandler(
        Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<Uri> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!);
            return Task.FromResult(respond(request));
        }
    }
}
