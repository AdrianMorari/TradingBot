using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TradingBot.Application;
using TradingBot.Domain;
using TradingBot.Infrastructure;

namespace TradingBot.Tests;

public sealed class ConcurrencyTests
{
    [Fact]
    public async Task ConcurrentBuysCannotBypassPositionLimit()
    {
        var path = Path.Combine(Path.GetTempPath(), $"tradingbot-concurrency-{Guid.NewGuid():N}.db");
        var options = new DbContextOptionsBuilder<TradingBotDbContext>().UseSqlite($"Data Source={path};Pooling=False;Default Timeout=10").Options;
        try
        {
            await using (var db = new TradingBotDbContext(options)) await db.Database.EnsureCreatedAsync();
            var tasks = Enumerable.Range(0, 8).Select(_ => Task.Run(async () =>
            {
                await using var db = new TradingBotDbContext(options);
                var settings = new RiskSettingsService(db, Options.Create(new RiskOptions { MaxOpenPositions = 1 }));
                var paper = new PaperTradingService(db, settings, Options.Create(new PaperTradingOptions()), new FakeMarket(), TimeProvider.System);
                try { await paper.PlaceOrderAsync(new("BTCUSDT", OrderSide.Buy, 1, 100, 90, null), default); return true; }
                catch (TradingConflictException) { return false; }
            }));
            var results = await Task.WhenAll(tasks);
            Assert.Equal(1, results.Count(success => success));
            await using var verify = new TradingBotDbContext(options);
            Assert.Equal(1, await verify.PaperPositions.CountAsync());
            Assert.Equal(1, await verify.PaperTrades.CountAsync());
        }
        finally { File.Delete(path); File.Delete(path + "-wal"); File.Delete(path + "-shm"); }
    }
}
