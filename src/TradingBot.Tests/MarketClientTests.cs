using System.Net;
using System.Text;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TradingBot.Application;
using TradingBot.Infrastructure;

namespace TradingBot.Tests;

public sealed class MarketClientTests
{
    [Fact]
    public async Task InvalidLimitsAreRejectedBeforeCallingExchange()
    {
        var handler = new StubHandler(_ => new(HttpStatusCode.OK));
        var client = Client(handler);
        await Assert.ThrowsAsync<ArgumentException>(() => client.GetCandlesAsync("BTCUSDT", "1h", 1001, default));
        await Assert.ThrowsAsync<ArgumentException>(() => client.GetCandlesAsync("BTCUSDT", "1m", 500, default));
        await Assert.ThrowsAsync<ArgumentException>(() => client.GetCandlesAsync("/malformed", "1h", 500, default));
        Assert.Empty(handler.Paths);
    }

    [Fact]
    public async Task CandlesAreCachedButMainnetAndTestnetDoNotShareCache()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var handler = new StubHandler(_ => Json("[[1735689600000,\"100\",\"102\",\"98\",\"101\",\"1\",1735693199999,\"101\",5]]"));
        var client = Client(handler, cache);
        var first = await client.GetCandlesAsync(" btcusdt ", "1h", 500, default);
        var second = await client.GetCandlesAsync("BTCUSDT", "1h", 500, default);
        Assert.Same(first, second);
        Assert.Equal("BTCUSDT", first[0].Symbol);
        var testnet = Client(handler, cache, true);
        await testnet.GetCandlesAsync("BTCUSDT", "1h", 500, default);
        Assert.Equal(2, handler.Paths.Count);
        Assert.StartsWith("https://data-api.binance.vision", handler.Paths[0]);
        Assert.StartsWith("https://testnet.binance.vision", handler.Paths[1]);
    }

    [Fact]
    public async Task UpstreamErrorsAreSanitized()
    {
        var client = Client(new StubHandler(_ => new(HttpStatusCode.Forbidden) { Content = new StringContent("private upstream debug details") }));
        var error = await Assert.ThrowsAsync<MarketDataException>(() => client.GetTickerAsync("BTCUSDT", default));
        Assert.DoesNotContain("private", error.Message);
    }

    [Fact]
    public async Task HistoricalRequestIncludesWarmupAndHonorsDateBounds()
    {
        var handler = new StubHandler(_ => Json("[]"));
        var client = Client(handler);
        var start = new DateTimeOffset(2025, 1, 20, 0, 0, 0, TimeSpan.Zero);
        await client.GetHistoricalCandlesAsync("BTCUSDT", "1h", start, start.AddDays(1), default);
        Assert.Contains($"startTime={start.AddHours(-220).ToUnixTimeMilliseconds()}", handler.Paths[0]);
        Assert.Contains($"endTime={start.AddDays(1).ToUnixTimeMilliseconds()}", handler.Paths[0]);
        await Assert.ThrowsAsync<ArgumentException>(() => client.GetHistoricalCandlesAsync("BTCUSDT", "5m", start, start.AddYears(1), default));
    }

    private static BinanceMarketDataClient Client(StubHandler handler, IMemoryCache? cache = null, bool testnet = false) =>
        new(new HttpClient(handler), Options.Create(new BinanceOptions { MarketDataUseTestnet = testnet }), NullLogger<BinanceMarketDataClient>.Instance, cache ?? new MemoryCache(new MemoryCacheOptions()));
    private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> response) : HttpMessageHandler
    {
        public List<string> Paths { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        { Paths.Add(request.RequestUri!.ToString()); return Task.FromResult(response(request)); }
    }
}
