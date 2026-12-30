using ExchangeRateLite.Library.Helpers;
using ExchangeRateLite.Library.Models;

namespace ExchangeRateLite.Library.Services;

public sealed class ApplicationInitializationService : IApplicationInitializationService
{
    private readonly ILocalDatabase _database;
    private readonly ICurrencyCatalogService _catalog;
    private readonly IExchangeRateService _rates;
    private readonly IRateCacheStorage _cache;
    private readonly IDateTimeProvider _clock;
    private readonly IUserDataMigrationService? _userDataMigration;
    private readonly IAppLogger? _logger;

    public ApplicationInitializationService(
        ILocalDatabase database,
        ICurrencyCatalogService catalog,
        IExchangeRateService rates,
        IRateCacheStorage cache,
        IDateTimeProvider clock,
        IUserDataMigrationService? userDataMigration = null,
        IAppLogger? logger = null)
    {
        _database = database;
        _catalog = catalog;
        _rates = rates;
        _cache = cache;
        _clock = clock;
        _userDataMigration = userDataMigration;
        _logger = logger;
    }

    public async Task<InitializationResult> InitializeAsync(
        Action<string>? reportProgress = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            reportProgress?.Invoke("正在初始化本地工作区");
            await _database.InitializeAsync();
            var migrationReport = new MigrationReport();
            if (_userDataMigration is not null)
            {
                reportProgress?.Invoke("正在迁移旧版本本地数据");
                migrationReport = await _userDataMigration.MigrateAsync(
                    cancellationToken);
            }

            try
            {
                // Expiration only makes a snapshot stale. Keep it available
                // offline until the longer retention window has passed.
                await _cache.DeleteExpiredBeforeAsync(
                    _clock.Now.Subtract(AppConstants.CacheRetention),
                    cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                // Cache cleanup is best-effort and must not block startup.
                _ = _logger?.ErrorAsync(
                    "ApplicationInitializationService.CleanExpiredCache",
                    ex);
            }

            reportProgress?.Invoke("正在加载币种目录");
            var currencies = await _catalog.GetCurrenciesAsync(false, cancellationToken);
            if (currencies.Count == 0)
            {
                return new InitializationResult
                {
                    Success = false,
                    Message = "没有加载到任何币种。"
                };
            }

            reportProgress?.Invoke("正在检查最新汇率数据");
            var latest = await _rates.GetLatestAsync(
                AppConstants.DefaultBaseCurrency,
                false,
                cancellationToken,
                allowStaleCache: true);
            if (latest.IsFromCache)
            {
                _ = RefreshLatestInBackgroundAsync();
            }

            return new InitializationResult
            {
                Success = true,
                CacheSummary =
                    $"数据日期 {FormattingHelper.FormatDate(latest.DataDate)} · 抓取 {FormattingHelper.FormatDateTime(latest.FetchedAt)}",
                Message = latest.IsFromCache
                    ? latest.IsStale
                        ? "已载入过期缓存，正在后台尝试刷新。"
                        : "已载入本地缓存，正在后台检查汇率更新。"
                    : "汇率数据已更新。",
                WarningMessage = migrationReport.HasWarnings
                    ? string.Join(
                        Environment.NewLine,
                        migrationReport.Warnings)
                    : string.Empty
            };
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            if (_logger is not null)
            {
                await _logger.ErrorAsync(
                    "ApplicationInitializationService.Initialize",
                    ex);
            }

            return new InitializationResult
            {
                Success = false,
                Message = $"初始化失败：{ex.Message}"
            };
        }
    }

    private async Task RefreshLatestInBackgroundAsync()
    {
        try
        {
            var refreshed = await _rates.GetLatestAsync(
                AppConstants.DefaultBaseCurrency,
                true,
                CancellationToken.None);
            if (refreshed.RefreshFailed)
            {
                _ = _logger?.ErrorAsync(
                    "ApplicationInitializationService.BackgroundRefresh",
                    new InvalidOperationException(refreshed.FallbackReason));
            }
        }
        catch (Exception ex)
        {
            _ = _logger?.ErrorAsync(
                "ApplicationInitializationService.BackgroundRefresh",
                ex);
        }
    }
}
