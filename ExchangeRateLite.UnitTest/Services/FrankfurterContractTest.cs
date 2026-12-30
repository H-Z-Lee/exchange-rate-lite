using System.Text.Json;
using ExchangeRateLite.Library.DTOs;

namespace ExchangeRateLite.UnitTest.Services;

public class FrankfurterContractTest
{
    [Fact]
    public void CurrencyResponse_DeserializesV2SnakeCaseFields()
    {
        const string json =
            """
            [
              {
                "iso_code": "USD",
                "iso_numeric": "840",
                "name": "United States Dollar",
                "symbol": "$",
                "type": "currency",
                "start_date": "1999-01-04",
                "end_date": "2026-11-29"
              }
            ]
            """;

        var result = JsonSerializer.Deserialize<List<CurrencyResponseItem>>(json);

        var currency = Assert.Single(result!);
        Assert.Equal("USD", currency.IsoCode);
        Assert.Equal("840", currency.IsoNumeric);
        Assert.Equal("currency", currency.Type);
        Assert.Equal("1999-01-04", currency.StartDate);
        Assert.Equal("2026-11-29", currency.EndDate);
    }

    [Fact]
    public void RateResponse_DeserializesV2ArrayShape()
    {
        const string json =
            """
            [
              {
                "date": "2026-11-29",
                "base": "CNY",
                "quote": "USD",
                "rate": 0.15028
              }
            ]
            """;

        var result = JsonSerializer.Deserialize<List<RateResponseItem>>(json);

        var rate = Assert.Single(result!);
        Assert.Equal(new DateTime(2026, 11, 29).ToString("yyyy-MM-dd"), rate.Date);
        Assert.Equal("CNY", rate.Base);
        Assert.Equal("USD", rate.Quote);
        Assert.Equal(0.15028m, rate.Rate);
    }
}
