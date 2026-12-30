using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using ExchangeRateLite.Library.Helpers;
using ExchangeRateLite.Library.Models;

namespace ExchangeRateLite.Library.Services;

public sealed class ExchangeRateService : IExchangeRateService
{
    private static readonly JsonSerializerOptions SerializerOptions = new();

    private readonly IFinancialDataClient _client;
    private readonly IRateCacheStorage _cache;
    private readonly IDateTimeProvider _clock;
    private readonly IAppLogger? _logger;
    private readonly ConcurrentDictionary<string, Task<ExchangeRateSnapshot>>
        _latestRequests = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, Task<RateRangeSnapshot>>
        _rangeRequests = new(StringComparer.OrdinalIgnoreCase);

    public ExchangeRateService(
        IFinancialDataClient client,
        IRateCacheStorage cache,
        IDateTimeProvider clock,
        IAppLogger? logger = null)
    {
        _client = client;
        _cache = cache;
        _clock = clock;
        _logger = logger;
    }

    public async Task<ExchangeRateSnapshot> GetLatestAsync(
        string baseCurrency,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default,
        bool allowStaleCache = false)
    {
        var baseCode = Normalize(baseCurrency);
        var cacheKey = $"latest:v2:{baseCode}";
        var cacheRecord = await _cache.GetAsync(cacheKey, cancellationToken);

        if (!forceRefresh && cacheRecord is not null &&
            (cacheRecord.ExpiresAt > _clock.Now || allowStaleCache))
        {
            try
            {
                return FromCache(
                    cacheRecord,
                    baseCode,
                    cacheRecord.ExpiresAt <= _clock.Now);
            }
            catch (Exception ex) when (IsCorruptCacheException(ex))
            {
                _ = _logger?.ErrorAsync("ExchangeRateService.CorruptLatestCache", ex);
                await _cache.DeleteAsync(cacheKey, cancellationToken);
                cacheRecord = null;
            }
        }

        return await WaitForSharedRequestAsync(
            _latestRequests,
            cacheKey,
            () => LoadLatestAsync(
                baseCode,
                cacheKey,
                cacheRecord,
                CancellationToken.None),
            cancellationToken);
    }

    public async Task<RateRangeSnapshot> GetRangeAsync(
        string baseCurrency,
        DateOnly startDate,
        DateOnly endDate,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default,
        IReadOnlyCollection<string>? quoteCurrencies = null)
    {
        if (startDate > endDate)
        {
            throw new ArgumentException("开始日期不能晚于结束日期。");
        }

        var baseCode = Normalize(baseCurrency);
        var normalizedQuotes = quoteCurrencies?
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => p.Trim().ToUpperInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(p => p, StringComparer.Ordinal)
            .ToList();
        var quoteCachePart = normalizedQuotes is { Count: > 0 }
            ? string.Join('-', normalizedQuotes)
            : "all";
        var cacheKeyPrefix = $"range:v2:{baseCode}:{quoteCachePart}:";
        var cacheKey = FormattableString.Invariant(
            $"{cacheKeyPrefix}{startDate:yyyyMMdd}:{endDate:yyyyMMdd}");
        var cacheRecord = await _cache.GetAsync(cacheKey, cancellationToken);

        if (!forceRefresh && cacheRecord is not null &&
            cacheRecord.ExpiresAt > _clock.Now)
        {
            try
            {
                return RangeFromCache(cacheRecord, baseCode, startDate, endDate, false);
            }
            catch (Exception ex) when (IsCorruptCacheException(ex))
            {
                _ = _logger?.ErrorAsync("ExchangeRateService.CorruptRangeCache", ex);
                await _cache.DeleteAsync(cacheKey, cancellationToken);
                cacheRecord = null;
            }
        }

        return await WaitForSharedRequestAsync(
            _rangeRequests,
            cacheKey,
            () => LoadRangeAsync(
                baseCode,
                startDate,
                endDate,
                normalizedQuotes,
                cacheKeyPrefix,
                cacheKey,
                cacheRecord,
                CancellationToken.None),
            cancellationToken);
    }

    private static Task<T> WaitForSharedRequestAsync<T>(
        ConcurrentDictionary<string, Task<T>> requests,
        string cacheKey,
        Func<Task<T>> load,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var request = requests.GetOrAdd(cacheKey, completion.Task);
        if (ReferenceEquals(request, completion.Task))
        {
            _ = CompleteRequestAsync();
        }
        return request.WaitAsync(cancellationToken);

        async Task CompleteRequestAsync()
        {
            try
            {
                var result = await load().ConfigureAwait(false);
                requests.TryRemove(cacheKey, out _);
                completion.SetResult(result);
            }
            catch (Exception ex)
            {
                requests.TryRemove(cacheKey, out _);
                completion.SetException(ex);
                // Every caller may have canceled its own wait before the shared request failed.
                _ = completion.Task.Exception;
            }
        }
    }

    private async Task<ExchangeRateSnapshot> LoadLatestAsync(
        string baseCode,
        string cacheKey,
        RateCacheRecord? cacheRecord,
        CancellationToken cancellationToken)
    {
        try
        {
            var response = await _client.GetLatestAsync(baseCode, cancellationToken);
            var rateDates = response.RateDates.ToDictionary(
                p => p.Key,
                p => ParseDate(p.Value),
                StringComparer.OrdinalIgnoreCase);
            var dataDate = rateDates.Values.DefaultIfEmpty(_clock.Today).Max();
            var snapshot = new ExchangeRateSnapshot
            {
                BaseCurrency = baseCode,
                DataDate = dataDate,
                FetchedAt = _clock.Now,
                Rates = new Dictionary<string, decimal>(
                    response.Rates,
                    StringComparer.OrdinalIgnoreCase),
                RateDates = rateDates
            };

            await TrySaveLatestCacheAsync(cacheKey, snapshot, cancellationToken);
            return snapshot;
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception networkException) when (cacheRecord is not null)
        {
            try
            {
                return FromCache(
                    cacheRecord,
                    baseCode,
                    cacheRecord.ExpiresAt <= _clock.Now,
                    networkException.Message);
            }
            catch (Exception ex) when (IsCorruptCacheException(ex))
            {
                _ = _logger?.ErrorAsync("ExchangeRateService.ExpiredLatestCache", ex);
                await _cache.DeleteAsync(cacheKey, cancellationToken);
                throw new InvalidOperationException(
                    "汇率缓存已损坏，并且网络请求失败。",
                    networkException);
            }
        }
        catch (OperationCanceledException ex)
        {
            throw new TimeoutException(
                "请求汇率超时，请检查网络后重试。",
                ex);
        }
    }

    private async Task<RateRangeSnapshot> LoadRangeAsync(
        string baseCode,
        DateOnly startDate,
        DateOnly endDate,
        IReadOnlyCollection<string>? normalizedQuotes,
        string cacheKeyPrefix,
        string cacheKey,
        RateCacheRecord? cacheRecord,
        CancellationToken cancellationToken)
    {
        try
        {
            var response = await _client.GetRangeAsync(
                baseCode,
                startDate,
                endDate,
                normalizedQuotes,
                cancellationToken);
            var items = response.Items
                .Where(p =>
                {
                    var date = ParseDate(p.Date);
                    return date >= startDate && date <= endDate;
                })
                .GroupBy(p => p.Date, StringComparer.Ordinal)
                .Select(group => new RateDateSnapshot
                {
                    Date = ParseDate(group.Key),
                    Rates = group
                        .GroupBy(p => p.Quote, StringComparer.OrdinalIgnoreCase)
                        .ToDictionary(
                            p => p.Key,
                            p => p.First().Rate,
                            StringComparer.OrdinalIgnoreCase)
                })
                .OrderBy(p => p.Date)
                .ToList();

            if (items.Count == 0)
            {
                throw new InvalidOperationException("所选区间没有可用汇率数据。");
            }

            var snapshot = new RateRangeSnapshot
            {
                BaseCurrency = baseCode,
                StartDate = startDate,
                EndDate = endDate,
                FetchedAt = _clock.Now,
                Items = items
            };
            await TrySaveRangeCacheAsync(cacheKey, snapshot, cancellationToken);
            return snapshot;
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception networkException)
        {
            var corruptExactCache = false;
            if (cacheRecord is not null)
            {
                try
                {
                    return RangeFromCache(
                        cacheRecord,
                        baseCode,
                        startDate,
                        endDate,
                        cacheRecord.ExpiresAt <= _clock.Now,
                        networkException.Message);
                }
                catch (Exception ex) when (IsCorruptCacheException(ex))
                {
                    _ = _logger?.ErrorAsync("ExchangeRateService.ExpiredRangeCache", ex);
                    await _cache.DeleteAsync(cacheKey, cancellationToken);
                    corruptExactCache = true;
                }
            }

            var overlapping = await FindOverlappingRangeAsync(
                cacheKeyPrefix, baseCode, startDate, endDate, cancellationToken);
            if (overlapping is not null)
            {
                return MarkRangeCache(overlapping, true, networkException.Message);
            }

            if (corruptExactCache)
            {
                throw new InvalidOperationException(
                    "走势缓存已损坏，并且网络请求失败。",
                    networkException);
            }

            if (networkException is OperationCanceledException)
            {
                throw new TimeoutException(
                    "请求走势数据超时，请检查网络后重试。",
                    networkException);
            }

            throw;
        }
    }

    private async Task<RateRangeSnapshot?> FindOverlappingRangeAsync(
        string cacheKeyPrefix,
        string baseCode,
        DateOnly startDate,
        DateOnly endDate,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<RateCacheRecord> candidates;
        try
        {
            candidates = await _cache.FindRangeCandidatesAsync(
                cacheKeyPrefix, startDate, _clock.Now.Subtract(AppConstants.CacheRetention),
                cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _ = _logger?.ErrorAsync("ExchangeRateService.FindRangeCache", ex);
            return null;
        }

        RateRangeSnapshot? best = null;
        foreach (var candidate in candidates)
        {
            try
            {
                var snapshot = ReadRangeCache(candidate, baseCode);
                snapshot.Items.RemoveAll(item => item.Date < startDate || item.Date > endDate);
                if (snapshot.Items.Count > (best?.Items.Count ?? 0))
                {
                    best = snapshot;
                }
            }
            catch (Exception ex) when (IsCorruptCacheException(ex))
            {
                _ = _logger?.ErrorAsync("ExchangeRateService.OverlappingRangeCache", ex);
            }
        }

        if (best is not null)
        {
            best.StartDate = startDate;
            best.EndDate = endDate;
        }

        return best;
    }

    private async Task TrySaveLatestCacheAsync(
        string cacheKey,
        ExchangeRateSnapshot snapshot,
        CancellationToken cancellationToken)
    {
        try
        {
            await _cache.SaveAsync(
                new RateCacheRecord
                {
                    CacheKey = cacheKey,
                    Payload = JsonSerializer.Serialize(snapshot, SerializerOptions),
                    DataDate = snapshot.DataDate.ToDateTime(TimeOnly.MinValue),
                    FetchedAt = snapshot.FetchedAt,
                    ExpiresAt = snapshot.FetchedAt.Add(AppConstants.CacheLifetime)
                },
                cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // A cache write failure must not discard a successful network response.
            _ = _logger?.ErrorAsync("ExchangeRateService.SaveLatestCache", ex);
        }
    }

    private async Task TrySaveRangeCacheAsync(
        string cacheKey,
        RateRangeSnapshot snapshot,
        CancellationToken cancellationToken)
    {
        try
        {
            await _cache.SaveAsync(
                new RateCacheRecord
                {
                    CacheKey = cacheKey,
                    Payload = JsonSerializer.Serialize(snapshot, SerializerOptions),
                    DataDate = snapshot.Items[^1].Date.ToDateTime(TimeOnly.MinValue),
                    FetchedAt = snapshot.FetchedAt,
                    ExpiresAt = snapshot.FetchedAt.Add(AppConstants.CacheLifetime)
                },
                cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // A cache write failure must not discard a successful network response.
            _ = _logger?.ErrorAsync("ExchangeRateService.SaveRangeCache", ex);
        }
    }

    private static ExchangeRateSnapshot FromCache(
        RateCacheRecord record,
        string baseCode,
        bool isStale,
        string? fallbackReason = null)
    {
        var snapshot = ReadCachedSnapshot<ExchangeRateSnapshot>(record);
        if (!string.Equals(snapshot.BaseCurrency, baseCode, StringComparison.OrdinalIgnoreCase) ||
            snapshot.DataDate == default || !HasValidRates(snapshot.Rates) ||
            snapshot.RateDates is null || snapshot.RateDates.Values.Any(date => date == default))
        {
            throw new InvalidOperationException("汇率缓存缺少有效的币种、日期或汇率。");
        }

        snapshot.IsFromCache = true;
        snapshot.IsStale = isStale;
        snapshot.RefreshFailed = fallbackReason is not null;
        snapshot.FallbackReason = fallbackReason ?? string.Empty;
        return snapshot;
    }

    private static RateRangeSnapshot RangeFromCache(
        RateCacheRecord record,
        string baseCode,
        DateOnly startDate,
        DateOnly endDate,
        bool isStale,
        string? fallbackReason = null)
    {
        var snapshot = ReadRangeCache(record, baseCode);
        if (snapshot.StartDate != startDate || snapshot.EndDate != endDate)
        {
            throw new InvalidOperationException("走势缓存与查询的日期范围不符。");
        }

        return MarkRangeCache(snapshot, isStale, fallbackReason);
    }

    private static RateRangeSnapshot ReadRangeCache(RateCacheRecord record, string baseCode)
    {
        var snapshot = ReadCachedSnapshot<RateRangeSnapshot>(record);
        if (!string.Equals(snapshot.BaseCurrency, baseCode, StringComparison.OrdinalIgnoreCase) ||
            snapshot.StartDate == default || snapshot.StartDate > snapshot.EndDate ||
            snapshot.Items is null || snapshot.Items.Any(item => item is null))
        {
            throw new InvalidOperationException("走势缓存与查询的币种或日期范围不符。");
        }

        snapshot.Items = snapshot.Items
            .Where(p => p.Date >= snapshot.StartDate && p.Date <= snapshot.EndDate)
            .ToList();
        if (snapshot.Items.Count == 0 || snapshot.Items.Any(item => !HasValidRates(item.Rates)))
        {
            throw new InvalidOperationException("走势缓存没有有效的日期或汇率。");
        }

        return snapshot;
    }

    private static RateRangeSnapshot MarkRangeCache(
        RateRangeSnapshot snapshot,
        bool isStale,
        string? fallbackReason)
    {
        snapshot.IsFromCache = true;
        snapshot.IsStale = isStale;
        snapshot.RefreshFailed = fallbackReason is not null;
        snapshot.FallbackReason = fallbackReason ?? string.Empty;
        return snapshot;
    }

    private static bool HasValidRates(Dictionary<string, decimal>? rates) =>
        rates is { Count: > 0 } &&
        rates.All(rate => !string.IsNullOrWhiteSpace(rate.Key) && rate.Value > 0m);

    private static T ReadCachedSnapshot<T>(RateCacheRecord record) where T : class
    {
        if (string.IsNullOrWhiteSpace(record.Payload))
        {
            throw new InvalidOperationException("汇率缓存内容为空。");
        }

        return JsonSerializer.Deserialize<T>(record.Payload, SerializerOptions)
               ?? throw new InvalidOperationException("汇率缓存损坏。");
    }

    private static bool IsCorruptCacheException(Exception exception) =>
        exception is JsonException or InvalidOperationException;

    private static string Normalize(string currency) =>
        string.IsNullOrWhiteSpace(currency)
            ? throw new ArgumentException("币种不能为空。", nameof(currency))
            : currency.Trim().ToUpperInvariant();

    private static DateOnly ParseDate(string value) =>
        DateOnly.TryParseExact(
            value,
            "yyyy-MM-dd",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var date)
            ? date
            : throw new InvalidOperationException($"无法解析汇率日期：{value}");
}
