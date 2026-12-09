using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using TradingBot.Application;
using TradingBot.Domain;
using TradingBot.Infrastructure;
using Xunit;

namespace TradingBot.PostgresTests;

public sealed class PostgresTests
{
    [Fact]
    public async Task ConcurrentBuysCannotBypassLimitOnPostgres()
    {
        await using var fixture = await DatabaseFixture.CreateAsync();
        var tasks = Enumerable.Range(0, 8).Select(async _ =>
        {
            await using var db = fixture.Context();
            var settings = new RiskSettingsService(db, Options.Create(new RiskOptions { MaxOpenPositions = 1 }));
            var paper = new PaperTradingService(db, settings, Options.Create(new PaperTradingOptions()), new Market(), TimeProvider.System);
            try { await paper.PlaceOrderAsync(new("BTCUSDT", OrderSide.Buy, 1, 100, 90, null), default); return true; }
            catch (TradingConflictException) { return false; }
        });
        Assert.Equal(1, (await Task.WhenAll(tasks)).Count(success => success));
        await using var verify = fixture.Context();
        Assert.Equal(1, await verify.PaperPositions.CountAsync());
        Assert.Equal(1, await verify.PaperTrades.CountAsync());
        Assert.True((await verify.PaperAccounts.SingleAsync()).CashBalance < 10000);
    }

    [Fact]
    public async Task ImportPreservesRowsAndSequencesAndRejectsNonemptyDestination()
    {
        await using var fixture = await DatabaseFixture.CreateAsync();
        var path = Path.Combine(Path.GetTempPath(), $"tradingbot-import-{Guid.NewGuid():N}.db");
        try
        {
            await using (var source = new TradingBotDbContext(new DbContextOptionsBuilder<TradingBotDbContext>().UseSqlite($"Data Source={path};Pooling=False").Options))
            {
                await source.Database.EnsureCreatedAsync();
                source.PaperAccounts.Add(new PaperAccount { Id = 1, CashBalance = 4321.12m });
                source.PaperPositions.Add(new PaperPosition { Id = 42, Symbol = "BTCUSDT", Quantity = 0.01m, EntryPrice = 60000, EntryFeeRemaining = 0.6m });
                source.AppSettings.Add(new AppSetting { Key = "telegram:checkpoint", Value = "preserve" });
                await source.SaveChangesAsync();
            }
            Assert.Equal(3, await SqliteToPostgresMigration.ImportAsync(path, fixture.Connection));
            await using var verify = fixture.Context();
            Assert.Equal(4321.12m, (await verify.PaperAccounts.SingleAsync()).CashBalance);
            Assert.Equal(0.6m, (await verify.PaperPositions.SingleAsync()).EntryFeeRemaining);
            Assert.Equal("preserve", (await verify.AppSettings.SingleAsync()).Value);
            var next = new PaperPosition { Symbol = "ETHUSDT", Quantity = 1, EntryPrice = 100 };
            verify.PaperPositions.Add(next);
            await verify.SaveChangesAsync();
            Assert.True(next.Id > 42);
            await Assert.ThrowsAsync<InvalidOperationException>(() => SqliteToPostgresMigration.ImportAsync(path, fixture.Connection));
            Assert.Equal(2, await verify.PaperPositions.CountAsync());
        }
        finally { File.Delete(path); File.Delete(path + "-wal"); File.Delete(path + "-shm"); }
    }

    [Fact]
    public async Task ImportFailureRollsBackEarlierTables()
    {
        await using var fixture = await DatabaseFixture.CreateAsync();
        var path = Path.Combine(Path.GetTempPath(), $"tradingbot-import-rollback-{Guid.NewGuid():N}.db");
        try
        {
            await using (var source = new TradingBotDbContext(new DbContextOptionsBuilder<TradingBotDbContext>().UseSqlite($"Data Source={path};Pooling=False").Options))
            {
                await source.Database.EnsureCreatedAsync();
                source.Candles.Add(new Candle { Id = 87, Symbol = "BTCUSDT", Interval = "15m", OpenTime = DateTimeOffset.UtcNow, CloseTime = DateTimeOffset.UtcNow });
                await source.SaveChangesAsync();
            }
            await using var verify = fixture.Context();
            verify.AppSettings.Add(new AppSetting { Key = "existing", Value = "keep" });
            await verify.SaveChangesAsync();
            await Assert.ThrowsAsync<InvalidOperationException>(() => SqliteToPostgresMigration.ImportAsync(path, fixture.Connection));
            Assert.Equal(0, await verify.Candles.CountAsync());
            Assert.Equal("keep", (await verify.AppSettings.SingleAsync()).Value);
        }
        finally { File.Delete(path); File.Delete(path + "-wal"); File.Delete(path + "-shm"); }
    }

    private sealed class Market : IBinanceMarketDataClient
    {
        public Task<IReadOnlyList<string>> GetSymbolsAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<string>>(["BTCUSDT"]);
        public Task<TickerDto> GetTickerAsync(string symbol, CancellationToken ct) => Task.FromResult(new TickerDto(symbol, 100, 0, 1));
        public Task<IReadOnlyList<Candle>> GetCandlesAsync(string symbol, string interval, int limit, CancellationToken ct) => Task.FromResult<IReadOnlyList<Candle>>([]);
        public Task<IReadOnlyList<Candle>> GetHistoricalCandlesAsync(string symbol, string interval, DateTimeOffset? start, DateTimeOffset? end, CancellationToken ct) => Task.FromResult<IReadOnlyList<Candle>>([]);
    }

    private sealed class DatabaseFixture(string admin, string database, string connection) : IAsyncDisposable
    {
        public string Connection => connection;
        public TradingBotDbContext Context() => new(new DbContextOptionsBuilder<TradingBotDbContext>().UseNpgsql(connection).Options);
        public static async Task<DatabaseFixture> CreateAsync()
        {
            var admin = Environment.GetEnvironmentVariable("TEST_POSTGRES_CONNECTION")
                ?? throw new InvalidOperationException("Set TEST_POSTGRES_CONNECTION to an isolated PostgreSQL instance with CREATE DATABASE permission.");
            var database = "tradingbot_test_" + Guid.NewGuid().ToString("N");
            await using var server = new NpgsqlConnection(admin);
            await server.OpenAsync();
            await using var create = new NpgsqlCommand($"CREATE DATABASE {database}", server);
            await create.ExecuteNonQueryAsync();
            var fixture = new DatabaseFixture(admin, database, new NpgsqlConnectionStringBuilder(admin) { Database = database, Pooling = false }.ToString());
            await using var db = fixture.Context();
            await DatabaseInitializer.InitializeAsync(db, Options.Create(new PaperTradingOptions()));
            return fixture;
        }
        public async ValueTask DisposeAsync()
        {
            await using var server = new NpgsqlConnection(admin);
            await server.OpenAsync();
            await using var drop = new NpgsqlCommand($"DROP DATABASE {database} WITH (FORCE)", server);
            await drop.ExecuteNonQueryAsync();
        }
    }
}
