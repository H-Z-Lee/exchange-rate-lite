using System.Text.Json;
using ExchangeRateLite.Library.DTOs;
using ExchangeRateLite.Library.Models;
using ExchangeRateLite.Library.Services;
using Moq;

namespace ExchangeRateLite.UnitTest.Services;

public class ExchangeRateServiceTest
{
    private static readonly DateTime Now = new(2026, 11, 28, 10, 0, 0);

    [Fact]
    public async Task GetLatest_ValidCache_DoesNotCallNetwork()
    {
        var snapshot = new ExchangeRateSnapshot
        {
            BaseCurrency = "CNY",
            DataDate = new DateOnly(2026, 11, 27),
            FetchedAt = Now.AddHours(-1),
            Rates = new Dictionary<string, decimal> { ["USD"] = 0.14m }
        };
        var cache = new Mock<IRateCacheStorage>();
        cache.Setup(p => p.GetAsync("latest:v2:CNY", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RateCacheRecord
            {
                CacheKey = "latest:v2:CNY",
                Payload = JsonSerializer.Serialize(snapshot),
                ExpiresAt = Now.AddHours(2)
            });
        var client = new Mock<IFinancialDataClient>();
        var service = CreateService(client, cache);

        var result = await service.GetLatestAsync("CNY");

        Assert.True(result.IsFromCache);
        Assert.False(result.IsStale);
        Assert.Equal(0.14m, result.GetRate("USD"));
        client.Verify(
            p => p.GetLatestAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task GetLatest_NetworkFailure_FallsBackToExpiredCache()
    {
        var snapshot = new ExchangeRateSnapshot
        {
            BaseCurrency = "CNY",
            DataDate = new DateOnly(2026, 11, 20),
            Rates = new Dictionary<string, decimal> { ["USD"] = 0.13m }
        };
        var cache = new Mock<IRateCacheStorage>();
        cache.Setup(p => p.GetAsync("latest:v2:CNY", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RateCacheRecord
            {
                CacheKey = "latest:v2:CNY",
                Payload = JsonSerializer.Serialize(snapshot),
                ExpiresAt = Now.AddDays(-1)
            });
        var client = new Mock<IFinancialDataClient>();
        client.Setup(p => p.GetLatestAsync("CNY", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("offline"));
        var service = CreateService(client, cache);

        var result = await service.GetLatestAsync("CNY", true);

        Assert.True(result.IsFromCache);
        Assert.True(result.IsStale);
        Assert.True(result.RefreshFailed);
        Assert.Equal(0.13m, result.GetRate("USD"));
    }

    [Fact]
    public async Task GetLatest_Timeout_FallsBackToCache()
    {
        var snapshot = new ExchangeRateSnapshot
        {
            BaseCurrency = "CNY",
            DataDate = new DateOnly(2026, 11, 20),
            Rates = new Dictionary<string, decimal> { ["USD"] = 0.13m }
        };
        var cache = new Mock<IRateCacheStorage>();
        cache.Setup(p => p.GetAsync("latest:v2:CNY", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RateCacheRecord
            {
                CacheKey = "latest:v2:CNY",
                Payload = JsonSerializer.Serialize(snapshot),
                ExpiresAt = Now.AddDays(-1)
            });
        var client = new Mock<IFinancialDataClient>();
        client.Setup(p => p.GetLatestAsync("CNY", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TaskCanceledException("timeout"));
        var service = CreateService(client, cache);

        var result = await service.GetLatestAsync("CNY", true);

        Assert.True(result.IsFromCache);
        Assert.True(result.RefreshFailed);
        Assert.Equal(0.13m, result.GetRate("USD"));
    }

    [Fact]
    public async Task GetRange_Timeout_FallsBackToCache()
    {
        var snapshot = new RateRangeSnapshot
        {
            BaseCurrency = "CNY",
            StartDate = new DateOnly(2026, 11, 20),
            EndDate = new DateOnly(2026, 11, 27),
            Items =
            [
                new RateDateSnapshot
                {
                    Date = new DateOnly(2026, 11, 20),
                    Rates = new Dictionary<string, decimal> { ["USD"] = 0.13m }
                }
            ]
        };
        var cache = new Mock<IRateCacheStorage>();
        cache.Setup(p => p.GetAsync(
                It.Is<string>(key => key.StartsWith("range:v2:CNY")),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RateCacheRecord
            {
                CacheKey = "range:v2:CNY:USD:20261120:20261127",
                Payload = JsonSerializer.Serialize(snapshot),
                ExpiresAt = Now.AddDays(-1)
            });
        var client = new Mock<IFinancialDataClient>();
        client.Setup(p => p.GetRangeAsync(
                "CNY",
                new DateOnly(2026, 11, 20),
                new DateOnly(2026, 11, 27),
                It.IsAny<IReadOnlyCollection<string>?>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TaskCanceledException("timeout"));
        var service = CreateService(client, cache);

        var result = await service.GetRangeAsync(
            "CNY",
            new DateOnly(2026, 11, 20),
            new DateOnly(2026, 11, 27),
            true,
            quoteCurrencies: ["USD"]);

        Assert.True(result.IsFromCache);
        Assert.True(result.RefreshFailed);
        Assert.Single(result.Items);
    }

    [Fact]
    public async Task GetLatest_ForceRefreshFailureWithFreshCache_MarksRefreshFailure()
    {
        var snapshot = new ExchangeRateSnapshot
        {
            BaseCurrency = "CNY",
            DataDate = new DateOnly(2026, 11, 28),
            Rates = new Dictionary<string, decimal> { ["USD"] = 0.15m }
        };
        var cache = new Mock<IRateCacheStorage>();
        cache.Setup(p => p.GetAsync("latest:v2:CNY", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RateCacheRecord
            {
                CacheKey = "latest:v2:CNY",
                Payload = JsonSerializer.Serialize(snapshot),
                ExpiresAt = Now.AddHours(1)
            });
        var client = new Mock<IFinancialDataClient>();
        client.Setup(p => p.GetLatestAsync("CNY", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("offline"));
        var service = CreateService(client, cache);

        var result = await service.GetLatestAsync("CNY", forceRefresh: true);

        Assert.True(result.IsFromCache);
        Assert.False(result.IsStale);
        Assert.True(result.RefreshFailed);
        Assert.Contains("offline", result.FallbackReason);
    }

    [Fact]
    public async Task GetLatest_AllowStaleCache_ReturnsBeforeNetwork()
    {
        var snapshot = new ExchangeRateSnapshot
        {
            BaseCurrency = "CNY",
            DataDate = new DateOnly(2026, 11, 20),
            Rates = new Dictionary<string, decimal> { ["USD"] = 0.13m }
        };
        var cache = new Mock<IRateCacheStorage>();
        cache.Setup(p => p.GetAsync("latest:v2:CNY", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RateCacheRecord
            {
                CacheKey = "latest:v2:CNY",
                Payload = JsonSerializer.Serialize(snapshot),
                ExpiresAt = Now.AddDays(-1)
            });
        var client = new Mock<IFinancialDataClient>();
        var service = CreateService(client, cache);

        var result = await service.GetLatestAsync(
            "CNY",
            allowStaleCache: true);

        Assert.True(result.IsFromCache);
        Assert.True(result.IsStale);
        client.Verify(
            p => p.GetLatestAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task GetLatest_Success_SavesCache()
    {
        var client = new Mock<IFinancialDataClient>();
        client.Setup(p => p.GetLatestAsync("CNY", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new LatestRatesResponse
            {
                Base = "CNY",
                Rates = new Dictionary<string, decimal>
                {
                    ["USD"] = 0.14m,
                    ["EUR"] = 0.13m
                },
                RateDates = new Dictionary<string, string>
                {
                    ["USD"] = "2026-11-29",
                    ["EUR"] = "2026-11-27"
                }
            });
        var cache = new Mock<IRateCacheStorage>();
        cache.Setup(p => p.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((RateCacheRecord?)null);
        var service = CreateService(client, cache);

        var result = await service.GetLatestAsync("CNY");

        Assert.False(result.IsFromCache);
        Assert.Equal(new DateOnly(2026, 11, 29), result.DataDate);
        Assert.Equal(new DateOnly(2026, 11, 29), result.GetRateDate("USD"));
        Assert.Equal(new DateOnly(2026, 11, 27), result.GetRateDate("EUR"));
        cache.Verify(
            p => p.SaveAsync(It.IsAny<RateCacheRecord>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task GetLatest_CacheWriteFailure_StillReturnsNetworkResult()
    {
        var client = new Mock<IFinancialDataClient>();
        client.Setup(p => p.GetLatestAsync("CNY", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new LatestRatesResponse
            {
                Base = "CNY",
                Rates = new Dictionary<string, decimal> { ["USD"] = 0.15m },
                RateDates = new Dictionary<string, string>
                {
                    ["USD"] = "2026-11-29"
                }
            });
        var cache = new Mock<IRateCacheStorage>();
        cache.Setup(p => p.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((RateCacheRecord?)null);
        cache.Setup(p => p.SaveAsync(
                It.IsAny<RateCacheRecord>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new IOException("disk full"));
        var service = CreateService(client, cache);

        var result = await service.GetLatestAsync("CNY");

        Assert.False(result.IsFromCache);
        Assert.Equal(0.15m, result.GetRate("USD"));
    }

    [Fact]
    public async Task GetLatest_ConcurrentRequests_ShareOneNetworkCall()
    {
        var completion = new TaskCompletionSource<LatestRatesResponse>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new Mock<IFinancialDataClient>();
        client.Setup(p => p.GetLatestAsync("CNY", It.IsAny<CancellationToken>()))
            .Returns(completion.Task);
        var cache = new Mock<IRateCacheStorage>();
        cache.Setup(p => p.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((RateCacheRecord?)null);
        var service = CreateService(client, cache);

        var first = service.GetLatestAsync("CNY");
        var second = service.GetLatestAsync("CNY");
        completion.SetResult(new LatestRatesResponse
        {
            Base = "CNY",
            Rates = new Dictionary<string, decimal> { ["USD"] = 0.15m },
            RateDates = new Dictionary<string, string>
            {
                ["USD"] = "2026-11-29"
            }
        });
        await Task.WhenAll(first, second);

        client.Verify(
            p => p.GetLatestAsync("CNY", It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task GetLatest_CanceledWaiter_DoesNotPoisonSharedRequest()
    {
        var completion = new TaskCompletionSource<LatestRatesResponse>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        var client = new Mock<IFinancialDataClient>();
        client.Setup(p => p.GetLatestAsync("CNY", It.IsAny<CancellationToken>()))
            .Returns(() =>
            {
                calls++;
                return calls == 1
                    ? completion.Task
                    : Task.FromResult(new LatestRatesResponse
                    {
                        Base = "CNY",
                        Rates = new Dictionary<string, decimal> { ["USD"] = 0.15m },
                        RateDates = new Dictionary<string, string>
                        {
                            ["USD"] = "2026-11-29"
                        }
                    });
            });
        var cache = new Mock<IRateCacheStorage>();
        cache.Setup(p => p.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((RateCacheRecord?)null);
        var service = CreateService(client, cache);
        using var cancellation = new CancellationTokenSource();

        var canceledCall = service.GetLatestAsync(
            "CNY",
            cancellationToken: cancellation.Token);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => canceledCall);
        var sharedCall = service.GetLatestAsync("CNY");
        completion.SetResult(new LatestRatesResponse
        {
            Base = "CNY",
            Rates = new Dictionary<string, decimal> { ["USD"] = 0.15m },
            RateDates = new Dictionary<string, string>
            {
                ["USD"] = "2026-11-29"
            }
        });
        var sharedResult = await sharedCall;
        await Task.Yield();
        var nextResult = await service.GetLatestAsync("CNY");

        Assert.Equal(0.15m, sharedResult.GetRate("USD"));
        Assert.Equal(0.15m, nextResult.GetRate("USD"));
        Assert.Equal(2, calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConcurrentCalls_JoinWhileFirstNetworkCallIsStarting(bool readRange)
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        var calls = 0;
        var timeout = TimeSpan.FromSeconds(10);
        var start = new DateOnly(2026, 11, 20);
        var end = new DateOnly(2026, 11, 27);
        var client = new Mock<IFinancialDataClient>();
        client.Setup(p => p.GetLatestAsync("CNY", It.IsAny<CancellationToken>()))
            .Returns(() => StartNetworkCall(new LatestRatesResponse
            {
                Base = "CNY",
                Rates = new() { ["USD"] = 0.14m },
                RateDates = new() { ["USD"] = "2026-11-27" }
            }));
        client.Setup(p => p.GetRangeAsync("CNY", start, end, null, It.IsAny<CancellationToken>()))
            .Returns(() => StartNetworkCall(new RangeRatesResponse
            {
                Base = "CNY",
                Items = [new() { Date = "2026-11-27", Base = "CNY", Quote = "USD", Rate = 0.14m }]
            }));
        var cache = new Mock<IRateCacheStorage>();
        cache.Setup(p => p.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((RateCacheRecord?)null);
        var service = CreateService(client, cache);

        Task ReadAsync() => readRange
            ? service.GetRangeAsync("CNY", start, end)
            : service.GetLatestAsync("CNY");

        var first = Task.Run(ReadAsync);
        Task second;
        try
        {
            await entered.Task.WaitAsync(timeout);
            second = ReadAsync();
            Assert.False(second.IsCompleted);
        }
        finally
        {
            release.Set();
        }

        await Task.WhenAll(first, second).WaitAsync(timeout);
        Assert.Equal(1, calls);

        Task<T> StartNetworkCall<T>(T response)
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                entered.SetResult();
                if (!release.Wait(timeout))
                {
                    throw new TimeoutException("The concurrent request did not join.");
                }
            }

            return Task.FromResult(response);
        }
    }

    [Theory]
    [InlineData("{broken")]
    [InlineData("{}")]
    [InlineData("{\"BaseCurrency\":\"EUR\",\"DataDate\":\"2026-11-27\",\"Rates\":{\"USD\":1}}")]
    [InlineData("{\"BaseCurrency\":\"CNY\",\"DataDate\":\"2026-11-27\",\"Rates\":null}")]
    [InlineData("{\"BaseCurrency\":\"CNY\",\"DataDate\":\"2026-11-27\",\"Rates\":{\"USD\":0}}")]
    public async Task GetLatest_CorruptCache_DeletesAndUsesNetwork(string payload)
    {
        var client = new Mock<IFinancialDataClient>();
        client.Setup(p => p.GetLatestAsync("CNY", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new LatestRatesResponse
            {
                Base = "CNY",
                Rates = new Dictionary<string, decimal> { ["USD"] = 0.15m },
                RateDates = new Dictionary<string, string>
                {
                    ["USD"] = "2026-11-29"
                }
            });
        var cache = new Mock<IRateCacheStorage>();
        cache.Setup(p => p.GetAsync("latest:v2:CNY", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RateCacheRecord
            {
                CacheKey = "latest:v2:CNY",
                Payload = payload,
                ExpiresAt = Now.AddHours(1)
            });
        var service = CreateService(client, cache);

        var result = await service.GetLatestAsync("CNY");

        Assert.False(result.IsFromCache);
        Assert.Equal(0.15m, result.GetRate("USD"));
        cache.Verify(
            p => p.DeleteAsync("latest:v2:CNY", It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[null]")]
    [InlineData("[{\"Date\":\"2026-11-01\",\"Rates\":{\"USD\":0.15}}]")]
    [InlineData("[{\"Date\":\"2026-11-27\",\"Rates\":null}]")]
    public async Task GetRange_InvalidCachedPoints_DeletesAndUsesNetwork(string items)
    {
        var start = new DateOnly(2026, 11, 20);
        var end = new DateOnly(2026, 11, 27);
        const string key = "range:v2:CNY:USD:20261120:20261127";
        var cache = new Mock<IRateCacheStorage>();
        cache.Setup(p => p.GetAsync(key, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RateCacheRecord
            {
                Payload = $$"""{"BaseCurrency":"CNY","StartDate":"2026-11-20","EndDate":"2026-11-27","Items":{{items}} }""",
                ExpiresAt = Now.AddHours(1)
            });
        var client = new Mock<IFinancialDataClient>();
        client.Setup(p => p.GetRangeAsync("CNY", start, end,
                It.IsAny<IReadOnlyCollection<string>?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RangeRatesResponse
            {
                Items = [new RateResponseItem { Date = "2026-11-27", Quote = "USD", Rate = 0.15m }]
            });

        var result = await CreateService(client, cache).GetRangeAsync(
            "CNY", start, end, quoteCurrencies: ["USD"]);

        Assert.False(result.IsFromCache);
        Assert.Equal(0.15m, Assert.Single(result.Items).Rates["USD"]);
        cache.Verify(p => p.DeleteAsync(key, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetRange_RejectsReversedDates()
    {
        var service = CreateService(
            new Mock<IFinancialDataClient>(),
            new Mock<IRateCacheStorage>());

        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.GetRangeAsync(
                "CNY",
                new DateOnly(2026, 11, 28),
                new DateOnly(2026, 11, 20)));
    }

    [Fact]
    public async Task GetRange_Success_MapsEveryPublishedDate()
    {
        var client = new Mock<IFinancialDataClient>();
        client.Setup(p => p.GetRangeAsync(
                "CNY",
                new DateOnly(2026, 11, 20),
                new DateOnly(2026, 11, 27),
                null,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RangeRatesResponse
            {
                Base = "CNY",
                Items =
                [
                    new RateResponseItem
                    {
                        Date = "2026-11-20",
                        Base = "CNY",
                        Quote = "USD",
                        Rate = 0.14m
                    },
                    new RateResponseItem
                    {
                        Date = "2026-11-21",
                        Base = "CNY",
                        Quote = "USD",
                        Rate = 0.15m
                    }
                ]
            });
        var cache = new Mock<IRateCacheStorage>();
        cache.Setup(p => p.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((RateCacheRecord?)null);
        var service = CreateService(client, cache);

        var range = await service.GetRangeAsync(
            "CNY",
            new DateOnly(2026, 11, 20),
            new DateOnly(2026, 11, 27));

        Assert.Equal(2, range.Items.Count);
        Assert.Equal(new DateOnly(2026, 11, 21), range.Items[1].Date);
    }

    [Fact]
    public async Task GetRange_DropsObservationsOutsideRequestedWindow()
    {
        var client = new Mock<IFinancialDataClient>();
        client.Setup(p => p.GetRangeAsync(
                "CNY",
                new DateOnly(2026, 11, 20),
                new DateOnly(2026, 11, 27),
                null,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RangeRatesResponse
            {
                Base = "CNY",
                Items =
                [
                    new RateResponseItem
                    {
                        Date = "2026-11-18",
                        Quote = "USD",
                        Rate = 0.13m
                    },
                    new RateResponseItem
                    {
                        Date = "2026-11-20",
                        Quote = "USD",
                        Rate = 0.14m
                    },
                    new RateResponseItem
                    {
                        Date = "2026-11-27",
                        Quote = "USD",
                        Rate = 0.15m
                    }
                ]
            });
        var cache = new Mock<IRateCacheStorage>();
        cache.Setup(p => p.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((RateCacheRecord?)null);
        var service = CreateService(client, cache);

        var range = await service.GetRangeAsync(
            "CNY",
            new DateOnly(2026, 11, 20),
            new DateOnly(2026, 11, 27));

        Assert.Equal(2, range.Items.Count);
        Assert.All(
            range.Items,
            item => Assert.InRange(
                item.Date,
                new DateOnly(2026, 11, 20),
                new DateOnly(2026, 11, 27)));
    }

    private static ExchangeRateService CreateService(
        Mock<IFinancialDataClient> client,
        Mock<IRateCacheStorage> cache)
    {
        var clock = new Mock<IDateTimeProvider>();
        clock.SetupGet(p => p.Now).Returns(Now);
        clock.SetupGet(p => p.Today).Returns(DateOnly.FromDateTime(Now));
        return new ExchangeRateService(client.Object, cache.Object, clock.Object);
    }
}
