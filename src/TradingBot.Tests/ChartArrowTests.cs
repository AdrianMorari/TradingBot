using TradingBot.Application;
using TradingBot.Domain;

namespace TradingBot.Tests;

public sealed class ChartArrowTests
{
    [Theory]
    [InlineData(99, 101, 50, 0, SignalAction.Buy)]
    [InlineData(100, 101, 48, 0, SignalAction.Buy)]
    [InlineData(101, 99, 50, 0, SignalAction.Sell)]
    [InlineData(100, 99, 52, 0, SignalAction.Sell)]
    [InlineData(99, 101, 47, 0, SignalAction.Hold)]
    [InlineData(99, 101, 50, -1, SignalAction.Hold)]
    [InlineData(101, 99, 53, 0, SignalAction.Hold)]
    [InlineData(101, 99, 50, 1, SignalAction.Hold)]
    [InlineData(101, 102, 80, -1, SignalAction.Hold)]
    [InlineData(99, 98, 20, -1, SignalAction.Hold)]
    [InlineData(99, 100, 50, 0, SignalAction.Hold)]
    public void MatchesChartCrossAndConfirmationRules(int previousEma, int currentEma, int rsi, int histogram, SignalAction expected)
    {
        var previous = new IndicatorSnapshot { Ema9 = previousEma, Ema21 = 100 };
        var current = new IndicatorSnapshot { Ema9 = currentEma, Ema21 = 100, Rsi14 = rsi, MacdHistogram = histogram };
        Assert.Equal(expected, ChartArrowSignals.Evaluate(previous, current));
    }

    [Fact]
    public void MissingEmaIsSilentAndMissingRsiMacdUsesExistingChartDefaults()
    {
        Assert.Equal(SignalAction.Hold, ChartArrowSignals.Evaluate(new(), new()));
        Assert.Equal(SignalAction.Buy, ChartArrowSignals.Evaluate(new() { Ema9 = 99, Ema21 = 100 }, new() { Ema9 = 101, Ema21 = 100 }));
    }

    [Fact]
    public void IncompleteCandleNeverProducesChartArrow()
    {
        var now = DateTimeOffset.Parse("2026-01-01T12:00:00Z");
        Candle[] candles = [new() { OpenTime = now.AddMinutes(-30), CloseTime = now.AddMinutes(-15) }, new() { OpenTime = now.AddMinutes(-15), CloseTime = now.AddMilliseconds(1) }];
        IndicatorSnapshot[] points = [new() { Ema9 = 99, Ema21 = 100 }, new() { Ema9 = 101, Ema21 = 100 }];
        Assert.Empty(ChartArrowSignals.Calculate(candles, points, now));
        candles[1].CloseTime = now.AddMilliseconds(-1);
        var arrow = Assert.Single(ChartArrowSignals.Calculate(candles, points, now));
        Assert.Equal(candles[1].OpenTime, arrow.Timestamp);
        Assert.Equal(SignalAction.Buy, arrow.Action);
        Assert.Equal(now, arrow.ConfirmedAt);
    }
}
