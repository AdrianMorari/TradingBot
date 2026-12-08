using Microsoft.Extensions.Options;
using TradingBot.Application;
using TradingBot.Application.Indicators;
using TradingBot.Domain;

namespace TradingBot.Tests;

public sealed class IndicatorTests
{
    [Fact]
    public void Ema_HandlesInsufficientDataGracefully()
    {
        var candles = MakeCandles(5);
        var result = IndicatorService.Ema(candles, 9);
        Assert.All(result, value => Assert.Null(value));
    }

    [Fact]
    public void Rsi_ReturnsValuesAfterWarmup()
    {
        var candles = MakeCandles(30);
        var result = IndicatorService.Rsi(candles, 14);
        Assert.Null(result[13]);
        Assert.True(result[14] is >= 0 and <= 100);
    }

    [Fact]
    public void RiskManager_RejectsInvalidStopLoss()
    {
        var manager = new RiskManager(Options.Create(new RiskOptions()));
        var decision = manager.Evaluate(10_000m, 0, 0, 100m, 100m, 2m, OrderSide.Buy);
        Assert.False(decision.IsAllowed);
    }

    [Fact]
    public void RiskManager_SizesPositionWithoutUsingFullBalance()
    {
        var manager = new RiskManager(Options.Create(new RiskOptions()));
        var decision = manager.Evaluate(10_000m, 0, 0, 100m, 95m, 2m, OrderSide.Buy);
        Assert.True(decision.IsAllowed);
        Assert.True(decision.PositionSize * 100m <= 2_500m);
    }

    private static List<Candle> MakeCandles(int count) =>
        Enumerable.Range(0, count).Select(i => new Candle
        {
            Symbol = "BTCUSDT",
            Interval = "1h",
            OpenTime = DateTimeOffset.UtcNow.AddHours(-count + i),
            CloseTime = DateTimeOffset.UtcNow.AddHours(-count + i + 1),
            Open = 100 + i,
            High = 102 + i,
            Low = 98 + i,
            Close = 101 + i,
            Volume = 1000 + i,
            QuoteVolume = 100_000 + i,
            NumberOfTrades = 100 + i
        }).ToList();
}
