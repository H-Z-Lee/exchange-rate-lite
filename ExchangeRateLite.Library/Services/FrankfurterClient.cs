using System.Globalization;
using System.Text.Json;
using ExchangeRateLite.Library.DTOs;

namespace ExchangeRateLite.Library.Services;

public sealed class FrankfurterClient : IFinancialDataClient
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient _httpClient;

    public FrankfurterClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<IReadOnlyDictionary<string, CurrencyResponseItem>> GetCurrenciesAsync(
        CancellationToken cancellationToken)
    {
        var json = await _httpClient.GetStringAsync("currencies", cancellationToken);
        var currencies = JsonSerializer.Deserialize<List<CurrencyResponseItem>>(
                             json,
                             SerializerOptions)
                         ?? throw new InvalidOperationException("币种目录返回为空。");
        return currencies
            .Where(p =>
                string.Equals(p.Type, "currency", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(p.IsoCode))
            .GroupBy(p => p.IsoCode, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                p => p.Key,
                p => p.First(),
                StringComparer.OrdinalIgnoreCase);
    }

    public async Task<LatestRatesResponse> GetLatestAsync(
        string baseCurrency,
        CancellationToken cancellationToken)
    {
        var baseCode = Uri.EscapeDataString(baseCurrency.ToUpperInvariant());
        var json = await _httpClient.GetStringAsync(
            $"rates?base={baseCode}",
            cancellationToken);
        var items = JsonSerializer.Deserialize<List<RateResponseItem>>(
                        json,
                        SerializerOptions)
                    ?? throw new InvalidOperationException("最新汇率返回为空。");
        if (items.Count == 0)
        {
            throw new InvalidOperationException("最新汇率返回为空。");
        }

        var latestItems = items
            .GroupBy(p => p.Quote, StringComparer.OrdinalIgnoreCase)
            .Select(group => group
                .OrderByDescending(p => p.Date, StringComparer.Ordinal)
                .First())
            .ToList();
        return new LatestRatesResponse
        {
            Base = baseCode,
            Rates = latestItems.ToDictionary(
                p => p.Quote,
                p => p.Rate,
                StringComparer.OrdinalIgnoreCase),
            RateDates = latestItems.ToDictionary(
                p => p.Quote,
                p => p.Date,
                StringComparer.OrdinalIgnoreCase)
        };
    }

    public async Task<RangeRatesResponse> GetRangeAsync(
        string baseCurrency,
        DateOnly startDate,
        DateOnly endDate,
        IReadOnlyCollection<string>? quoteCurrencies,
        CancellationToken cancellationToken)
    {
        var baseCode = Uri.EscapeDataString(baseCurrency.ToUpperInvariant());
        var start = startDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var end = endDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var quotes = quoteCurrencies is { Count: > 0 }
            ? $"&quotes={Uri.EscapeDataString(string.Join(',', quoteCurrencies.Select(p => p.ToUpperInvariant())))}"
            : string.Empty;
        var json = await _httpClient.GetStringAsync(
            $"rates?base={baseCode}&from={start}&to={end}{quotes}",
            cancellationToken);
        var items = JsonSerializer.Deserialize<List<RateResponseItem>>(
                        json,
                        SerializerOptions)
                    ?? throw new InvalidOperationException("历史汇率返回为空。");
        return new RangeRatesResponse
        {
            Base = baseCode,
            Items = items
        };
    }
}
