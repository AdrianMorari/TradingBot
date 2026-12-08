using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TradingBot.Application;
using TradingBot.Application.Indicators;
using TradingBot.Domain;
using TradingBot.Infrastructure;

namespace TradingBot.Tests;

public sealed class RegressionTests
{
    [Theory]
    [InlineData(OrderSide.Buy, 101)]
    [InlineData(OrderSide.Buy, 100)]
    [InlineData(OrderSide.Sell, 99)]
    [InlineData(OrderSide.Sell, 100)]
    public void StopsMustBeOnProtectiveSide(OrderSide side, int stop) =>
        Assert.False(new RiskManager(Options.Create(new RiskOptions())).Evaluate(10000, 0, 0, 100, stop, 1, side).IsAllowed);

    [Fact]
    public void RiskSizeRoundsDownAndReportsActualExposure()
    {
        var result = new RiskManager(Options.Create(new RiskOptions())).Evaluate(10000, 0, 0, 300, 299, 0, OrderSide.Buy);
        Assert.True(result.PositionSize * 300 <= 2500);
        Assert.Equal(result.PositionSize, result.RiskAmount);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void IndicatorsRejectInvalidPeriods(int period) => Assert.Throws<ArgumentOutOfRangeException>(() => IndicatorService.Sma([1m], period));

    [Fact]
    public void FlatRsiIsNeutralAndAtrSeedsAtExactPeriod()
    {
        var candles = Candles(20);
        Assert.Equal(50m, IndicatorService.Rsi(candles, 14)[14]);
        Assert.Equal(4m, IndicatorService.Atr(candles.Take(14).ToArray(), 14)[13]);
        Assert.Equal(candles[0].OpenTime, new IndicatorService().Calculate("BTCUSDT", "1h", candles)[0].Timestamp);
    }

    [Fact]
    public void StrategiesHandleEmptyInputAndUnknownNames()
    {
        ITradingStrategy[] strategies = [new TrendFollowingStrategy(), new MeanReversionStrategy(), new BreakoutStrategy()];
        foreach (var strategy in strategies) Assert.Equal(SignalAction.Hold, strategy.Evaluate("BTCUSDT", "1h", [], []).Action);
        Assert.Throws<ArgumentException>(() => new StrategyEngine(strategies).Resolve("typo"));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 0)]
    [InlineData(1, 1)]
    public async Task BacktestUsesNextOpenAndIncludesBothFees(int fee, int slippage)
    {
        var candles = Candles(224);
        candles[219].Close = 80; // A signal's close must not become its execution price.
        candles[220].Open = 100;
        candles[221].Open = 110;
        var service = new BacktestService(new FakeMarket(candles), new IndicatorService(), new StrategyEngine([new TestStrategy()]));
        var result = await service.RunAsync(new("BTCUSDT", "1h", null, null, "test", 10000, fee, slippage), default);
        var trade = Assert.Single(result.Trades);
        var entry = 100m * (1 + slippage / 100m);
        var exit = 110m * (1 - slippage / 100m);
        var quantity = 2500m / (entry * (1 + fee / 100m));
        var expected = quantity * (exit - entry) - quantity * (entry + exit) * fee / 100m;
        Assert.Equal(entry, trade.EntryPrice);
        Assert.Equal(candles[220].OpenTime, trade.OpenedAt);
        Assert.Equal(expected, trade.Pnl, 20);
        Assert.Equal(expected, result.EquityCurve[^1].Equity - 10000, 20);
        Assert.Equal(expected / 100, result.TotalReturnPercent, 20);
        Assert.Null(result.ProfitFactor);
    }

    [Fact]
    public async Task BacktestLiquidatesFinalPositionAndIncludesInitialDrawdown()
    {
        var service = new BacktestService(new FakeMarket(Candles(224)), new IndicatorService(), new StrategyEngine([new TestStrategy(false)]));
        var result = await service.RunAsync(new("BTCUSDT", "1h", null, null, "test", 10000, 1, 1), default);
        Assert.Single(result.Trades);
        Assert.True(result.Trades[0].Pnl < 0);
        Assert.True(result.MaxDrawdownPercent > 0);
        Assert.Equal(10000m, result.EquityCurve[0].Equity);
    }

    [Fact]
    public async Task BacktestRejectsInvalidBalanceDatesAndShortHistory()
    {
        var service = new BacktestService(new FakeMarket(Candles(10)), new IndicatorService(), new StrategyEngine([new TestStrategy()]));
        await Assert.ThrowsAsync<ArgumentException>(() => service.RunAsync(new("BTCUSDT", "1h", null, null, "test", 0, 0, 0), default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.RunAsync(new("BTCUSDT", "1h", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(-1), "test", 10000, 0, 0), default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.RunAsync(new("BTCUSDT", "1h", null, null, "test", 10000, 0, 0), default));
    }

    [Fact]
    public async Task PaperPartialAndFifoExitsReconcileCashAndPnl()
    {
        await using var fixture = await PaperFixture.CreateAsync();
        var paper = fixture.Paper;
        await paper.PlaceOrderAsync(new("btcusdt", OrderSide.Buy, 2, 100, 90, null), default);
        await paper.PlaceOrderAsync(new("BTCUSDT", OrderSide.Buy, 3, 110, 100, null), default);
        var partial = await paper.PlaceOrderAsync(new("BTCUSDT", OrderSide.Sell, 1, 120, null, null), default);
        Assert.Equal(19.78m, partial.RealizedPnl);
        var exit = await paper.PlaceOrderAsync(new("BTCUSDT", OrderSide.Sell, 0, 120, null, null), default);
        Assert.Equal(49.09m, exit.RealizedPnl);
        Assert.Empty(await paper.GetPositionsAsync(default));
        var account = await paper.GetAccountAsync(default);
        Assert.Equal(10068.87m, account.CashBalance);
        Assert.Equal(account.CashBalance, account.Equity);
        Assert.Equal(68.87m, account.DailyRealizedPnl);
        Assert.Equal(4, (await paper.GetTradesAsync(default)).Count);
    }

    [Fact]
    public async Task PersistedEmergencyStopBlocksBuyButAllowsExit()
    {
        await using var fixture = await PaperFixture.CreateAsync();
        await fixture.Paper.PlaceOrderAsync(new("BTCUSDT", OrderSide.Buy, 1, 100, 90, null), default);
        await fixture.Settings.SaveAsync(new RiskOptions { EmergencyStop = true }, default);
        Assert.True((await fixture.Settings.GetAsync(default)).EmergencyStop);
        await Assert.ThrowsAsync<TradingConflictException>(() => fixture.Paper.PlaceOrderAsync(new("BTCUSDT", OrderSide.Buy, 1, 100, 90, null), default));
        await fixture.Paper.PlaceOrderAsync(new("BTCUSDT", OrderSide.Sell, 0, 100, null, null), default);
        Assert.Empty(await fixture.Paper.GetPositionsAsync(default));
    }

    [Fact]
    public async Task RejectedOrdersDoNotChangeBalancesOrAuditHistory()
    {
        await using var fixture = await PaperFixture.CreateAsync();
        await fixture.Paper.GetAccountAsync(default);
        await Assert.ThrowsAsync<TradingConflictException>(() => fixture.Paper.PlaceOrderAsync(new("BTCUSDT", OrderSide.Buy, 10000, 100, 90, null), default));
        fixture.Db.ChangeTracker.Clear();
        Assert.Equal(10000m, (await fixture.Paper.GetAccountAsync(default)).CashBalance);
        Assert.Empty(await fixture.Paper.GetTradesAsync(default));
        Assert.Empty(await fixture.Db.AuditLogs.ToListAsync());
    }

    [Fact]
    public async Task DailyPnlRollsAtUtcMidnightAndEquityUsesMarketQuotes()
    {
        await using var fixture = await PaperFixture.CreateAsync();
        await fixture.Paper.PlaceOrderAsync(new("BTCUSDT", OrderSide.Buy, 1, 100, 90, null), default);
        Assert.Equal(9999.9m, (await fixture.Paper.GetAccountAsync(default)).Equity);
        await fixture.Paper.PlaceOrderAsync(new("BTCUSDT", OrderSide.Sell, 0, 110, null, null), default);
        fixture.Clock.Now = fixture.Clock.Now.AddDays(1);
        Assert.Equal(0, (await fixture.Paper.GetAccountAsync(default)).DailyRealizedPnl);
        await fixture.Paper.ResetAsync(default);
        Assert.Equal(10000m, (await fixture.Paper.GetAccountAsync(default)).CashBalance);
        Assert.NotEmpty(await fixture.Db.AuditLogs.ToListAsync());
    }

    [Fact]
    public async Task ExistingDatabaseUpgradeIsAdditiveAndIdempotent()
    {
        await using var fixture = await PaperFixture.CreateAsync();
        await fixture.Paper.PlaceOrderAsync(new("BTCUSDT", OrderSide.Buy, 1, 100, 90, null), default);
        await fixture.Db.Database.ExecuteSqlRawAsync("ALTER TABLE PaperPositions DROP COLUMN EntryFeeRemaining");
        fixture.Db.ChangeTracker.Clear();
        await DatabaseInitializer.InitializeAsync(fixture.Db, Options.Create(new PaperTradingOptions()));
        await DatabaseInitializer.InitializeAsync(fixture.Db, Options.Create(new PaperTradingOptions()));
        Assert.Equal(0.1m, (await fixture.Paper.GetPositionsAsync(default))[0].EntryFeeRemaining);
        Assert.Single(await fixture.Paper.GetTradesAsync(default));
    }

    internal static Candle[] Candles(int count) => Enumerable.Range(0, count).Select(i => new Candle
    {
        Symbol = "BTCUSDT", Interval = "1h", OpenTime = new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero).AddHours(i),
        CloseTime = new DateTimeOffset(2025, 1, 1, 0, 59, 59, TimeSpan.Zero).AddHours(i),
        Open = 100, Close = 100, High = 102, Low = 98, Volume = 1000
    }).ToArray();

    private sealed class TestStrategy(bool exit = true) : ITradingStrategy
    {
        public string Name => "test";
        public string Description => "Deterministic execution test";
        public StrategySignal Evaluate(string symbol, string interval, IReadOnlyList<Candle> candles, IReadOnlyList<IndicatorSnapshot> indicators)
        {
            Assert.Equal(candles.Count, indicators.Count);
            return new() { Action = candles.Count == 220 ? SignalAction.Buy : exit && candles.Count == 221 ? SignalAction.Exit : SignalAction.Hold };
        }
    }
}

internal sealed class FakeMarket(IReadOnlyList<Candle>? candles = null) : IBinanceMarketDataClient
{
    public Task<IReadOnlyList<string>> GetSymbolsAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<string>>(["BTCUSDT"]);
    public Task<IReadOnlyList<Candle>> GetCandlesAsync(string symbol, string interval, int limit, CancellationToken ct) => Task.FromResult(candles ?? []);
    public Task<IReadOnlyList<Candle>> GetHistoricalCandlesAsync(string symbol, string interval, DateTimeOffset? start, DateTimeOffset? end, CancellationToken ct) => Task.FromResult(candles ?? []);
    public Task<TickerDto> GetTickerAsync(string symbol, CancellationToken ct) => Task.FromResult(new TickerDto(symbol, 100, 0, 1000));
}
internal sealed class TestClock : TimeProvider
{
    public DateTimeOffset Now { get; set; } = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => Now;
}
internal sealed class PaperFixture : IAsyncDisposable
{
    private readonly SqliteConnection connection = new("Data Source=:memory:");
    public TradingBotDbContext Db { get; private set; } = null!;
    public RiskSettingsService Settings { get; private set; } = null!;
    public PaperTradingService Paper { get; private set; } = null!;
    public TestClock Clock { get; } = new();
    public static async Task<PaperFixture> CreateAsync()
    {
        var fixture = new PaperFixture();
        await fixture.connection.OpenAsync();
        fixture.Db = new(new DbContextOptionsBuilder<TradingBotDbContext>().UseSqlite(fixture.connection).Options);
        await fixture.Db.Database.EnsureCreatedAsync();
        fixture.Settings = new(fixture.Db, Options.Create(new RiskOptions()));
        fixture.Paper = new(fixture.Db, fixture.Settings, Options.Create(new PaperTradingOptions { SlippagePercent = 0 }), new FakeMarket(), fixture.Clock);
        return fixture;
    }
    public async ValueTask DisposeAsync() { await Db.DisposeAsync(); await connection.DisposeAsync(); }
}
