using System.Text.Json;
using ExchangeRateLite.Library.DTOs;
using ExchangeRateLite.Library.Models;

namespace ExchangeRateLite.Library.Services;

public sealed class CurrencyCatalogService : ICurrencyCatalogService
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly IFinancialDataClient _client;
    private readonly ICurrencyMetadataStorage _storage;
    private readonly IAppLogger? _logger;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private readonly Lazy<IReadOnlyDictionary<string, CurrencySeedEntry>> _seed;
    private IReadOnlyList<Currency>? _cached;
    private int _backgroundRefreshScheduled;

    public CurrencyCatalogService(
        IFinancialDataClient client,
        ICurrencyMetadataStorage storage,
        IAppLogger? logger = null)
    {
        _client = client;
        _storage = storage;
        _logger = logger;
        _seed = new Lazy<IReadOnlyDictionary<string, CurrencySeedEntry>>(LoadSeed);
    }

    public async Task<IReadOnlyList<Currency>> GetCurrenciesAsync(
        bool forceRefresh = false,
        CancellationToken cancellationToken = default)
    {
        var result = await LoadCurrenciesAsync(
            forceRefresh,
            cancellationToken);
        return result.Currencies;
    }

    public Task<CurrencyCatalogRefreshResult> RefreshAsync(
        CancellationToken cancellationToken = default) =>
        LoadCurrenciesAsync(true, cancellationToken);

    private async Task<CurrencyCatalogRefreshResult> LoadCurrenciesAsync(
        bool forceRefresh,
        CancellationToken cancellationToken)
    {
        if (!forceRefresh && _cached is { Count: > 0 })
        {
            ScheduleBackgroundRefresh();
            return Success(_cached);
        }

        await _refreshLock.WaitAsync(cancellationToken);
        try
        {
            var stored = await _storage.GetAllAsync(cancellationToken);
            if (!forceRefresh && stored.Count > 0)
            {
                _cached = stored.Select(ToCurrency).OrderBy(p => p.Code).ToList();
                ScheduleBackgroundRefresh();
                return Success(_cached);
            }

            try
            {
                var englishNames = await _client.GetCurrenciesAsync(cancellationToken);
                var merged = Merge(englishNames);
                try
                {
                    await _storage.SaveAllAsync(
                        merged.Select(ToMetadata).ToList(),
                        cancellationToken);
                }
                catch (OperationCanceledException)
                    when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    // The fresh network result remains usable if persistence fails.
                    _ = _logger?.ErrorAsync("CurrencyCatalogService.SaveMetadata", ex);
                }

                _cached = merged;
                Interlocked.Exchange(ref _backgroundRefreshScheduled, 1);
                return Success(merged);
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (stored.Count > 0)
            {
                _ = _logger?.ErrorAsync(
                    "CurrencyCatalogService.RefreshFallbackToStored",
                    ex);
                _cached = stored.Select(ToCurrency).OrderBy(p => p.Code).ToList();
                return Fallback(_cached, ex);
            }
            catch (Exception ex)
            {
                _ = _logger?.ErrorAsync(
                    "CurrencyCatalogService.RefreshFallbackToSeed",
                    ex);
                _cached = _seed.Value
                    .Select(p => ToCurrency(p.Key, p.Key, p.Value))
                    .OrderBy(p => p.Code)
                    .ToList();
                return Fallback(_cached, ex);
            }
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    private void ScheduleBackgroundRefresh()
    {
        if (Interlocked.Exchange(ref _backgroundRefreshScheduled, 1) != 0)
        {
            return;
        }

        _ = RefreshInBackgroundAsync();
    }

    private async Task RefreshInBackgroundAsync()
    {
        try
        {
            await GetCurrenciesAsync(
                true,
                CancellationToken.None);
        }
        catch (Exception ex)
        {
            _ = _logger?.ErrorAsync(
                "CurrencyCatalogService.BackgroundRefresh",
                ex);
        }
    }

    private IReadOnlyList<Currency> Merge(
        IReadOnlyDictionary<string, CurrencyResponseItem> responses)
    {
        var result = new List<Currency>(responses.Count + 1);
        foreach (var (code, response) in responses)
        {
            var normalized = code.ToUpperInvariant();
            var englishName = string.IsNullOrWhiteSpace(response.Name)
                ? normalized
                : response.Name;
            if (_seed.Value.TryGetValue(normalized, out var seed))
            {
                result.Add(ToCurrency(normalized, englishName, seed));
            }
            else
            {
                result.Add(new Currency
                {
                    Code = normalized,
                    DisplayName = englishName,
                    EnglishName = englishName,
                    Symbol = string.IsNullOrWhiteSpace(response.Symbol)
                        ? normalized
                        : response.Symbol,
                    DecimalDigits = 2,
                    IsKnown = false
                });
            }
        }

        if (result.All(p => p.Code != "CNY"))
        {
            result.Add(ToCurrency("CNY", "Chinese Yuan", _seed.Value["CNY"]));
        }

        return result.OrderBy(p => p.Code).ToList();
    }

    private Currency ToCurrency(CurrencyMetadata metadata)
    {
        if (_seed.Value.TryGetValue(metadata.Code, out var seed))
        {
            return ToCurrency(metadata.Code, metadata.EnglishName, seed);
        }

        return new Currency
        {
            Code = metadata.Code,
            DisplayName = metadata.DisplayName,
            EnglishName = metadata.EnglishName,
            Symbol = metadata.Symbol,
            DecimalDigits = metadata.DecimalDigits,
            IsKnown = true
        };
    }

    private static Currency ToCurrency(
        string code,
        string englishName,
        CurrencySeedEntry entry) => new()
        {
            Code = code,
            DisplayName = string.IsNullOrWhiteSpace(entry.DisplayName)
                ? code
                : entry.DisplayName,
            EnglishName = englishName,
            Symbol = entry.Symbol,
            DecimalDigits = entry.DecimalDigits,
            IsKnown = true
        };

    private static CurrencyMetadata ToMetadata(Currency currency) => new()
    {
        Code = currency.Code,
        DisplayName = currency.DisplayName,
        EnglishName = currency.EnglishName,
        Symbol = currency.Symbol,
        DecimalDigits = currency.DecimalDigits
    };

    private static CurrencyCatalogRefreshResult Success(
        IReadOnlyList<Currency> currencies) =>
        new() { Currencies = currencies };

    private static CurrencyCatalogRefreshResult Fallback(
        IReadOnlyList<Currency> currencies,
        Exception exception) =>
        new()
        {
            Currencies = currencies,
            RefreshFailed = true,
            FallbackReason = exception.Message
        };

    private static IReadOnlyDictionary<string, CurrencySeedEntry> LoadSeed()
    {
        using var stream = typeof(CurrencyCatalogService).Assembly
            .GetManifestResourceStream("currency-names.json")
            ?? throw new InvalidOperationException("币种中文资源缺失。");
        var result = JsonSerializer.Deserialize<Dictionary<string, CurrencySeedEntry>>(
                         stream,
                         SerializerOptions)
                     ?? new Dictionary<string, CurrencySeedEntry>();
        return result.ToDictionary(p => p.Key.ToUpperInvariant(), p => p.Value);
    }
}
