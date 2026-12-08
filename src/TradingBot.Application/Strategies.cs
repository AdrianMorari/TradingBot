using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TradingBot.Domain;

namespace TradingBot.Application;

public abstract class StrategyBase : ITradingStrategy
{
    public abstract string Name { get; }
    public abstract string Description { get; }
    public abstract StrategySignal Evaluate(string symbol, string interval, IReadOnlyList<Candle> candles, IReadOnlyList<IndicatorSnapshot> indicators);
    protected static StrategySignal Hold(string name, string symbol, string interval, Candle? candle, string reason) => new() { StrategyName = name, Symbol = symbol, Interval = interval, Action = SignalAction.Hold, Price = candle?.Close ?? 0, Reason = reason };
    protected static bool CrossedAbove(decimal? previousA, decimal? previousB, decimal? currentA, decimal? currentB) => previousA <= previousB && currentA > currentB;
    protected static bool CrossedBelow(decimal? previousA, decimal? previousB, decimal? currentA, decimal? currentB) => previousA >= previousB && currentA < currentB;
}

public sealed class TrendFollowingStrategy : StrategyBase
{
    public override string Name => "trend-following";
    public override string Description => "EMA cross trend filter with RSI and volume confirmation. Indicators are inputs, not profitability guarantees.";
    public override StrategySignal Evaluate(string symbol, string interval, IReadOnlyList<Candle> candles, IReadOnlyList<IndicatorSnapshot> indicators)
    {
        if (candles.Count < 201 || indicators.Count != candles.Count) return Hold(Name, symbol, interval, candles.LastOrDefault(), "Insufficient candles for trend strategy.");
        var last = indicators[^1]; var prev = indicators[^2]; var candle = candles[^1];
        if (CrossedAbove(prev.Ema9, prev.Ema21, last.Ema9, last.Ema21) && last.Ema200.HasValue && candle.Close > last.Ema200.Value && last.Rsi14 is >= 45m and <= 70m && last.VolumeMa.HasValue && candle.Volume > last.VolumeMa.Value)
            return new() { StrategyName = Name, Symbol = symbol, Interval = interval, Action = SignalAction.Buy, Price = candle.Close, Reason = "EMA 9 crossed above EMA 21 with trend, RSI, and volume confirmation." };
        if (CrossedBelow(prev.Ema9, prev.Ema21, last.Ema9, last.Ema21) || last.Rsi14 > 75m || (last.Ema50.HasValue && candle.Close < last.Ema50.Value))
            return new() { StrategyName = Name, Symbol = symbol, Interval = interval, Action = SignalAction.Exit, Price = candle.Close, Reason = "Trend exit rule triggered." };
        return Hold(Name, symbol, interval, candle, "No trend signal.");
    }
}

public sealed class MeanReversionStrategy : StrategyBase
{
    public override string Name => "mean-reversion";
    public override string Description => "Bollinger Band and RSI reversion strategy for non-trending conditions.";
    public override StrategySignal Evaluate(string symbol, string interval, IReadOnlyList<Candle> candles, IReadOnlyList<IndicatorSnapshot> indicators)
    {
        if (candles.Count < 220 || indicators.Count != candles.Count) return Hold(Name, symbol, interval, candles.LastOrDefault(), "Insufficient candles for mean reversion.");
        var last = indicators[^1]; var past = indicators[^6]; var candle = candles[^1];
        var emaSlope = last.Ema200.HasValue && past.Ema200 is > 0 ? Math.Abs((last.Ema200.Value - past.Ema200.Value) / past.Ema200.Value) : 1m;
        if (last.BollingerLower.HasValue && candle.Close <= last.BollingerLower.Value && last.Rsi14 < 30m && emaSlope < 0.01m)
            return new() { StrategyName = Name, Symbol = symbol, Interval = interval, Action = SignalAction.Buy, Price = candle.Close, Reason = "Lower band touch with oversold RSI in a low-slope market." };
        if (last.BollingerMiddle.HasValue && candle.Close >= last.BollingerMiddle.Value && last.Rsi14 > 55m)
            return new() { StrategyName = Name, Symbol = symbol, Interval = interval, Action = SignalAction.Sell, Price = candle.Close, Reason = "Price reverted to middle band with RSI recovery." };
        return Hold(Name, symbol, interval, candle, "No mean reversion signal.");
    }
}

public sealed class BreakoutStrategy : StrategyBase
{
    public override string Name => "breakout";
    public override string Description => "20-candle high breakout with volume and ATR filters.";
    public override StrategySignal Evaluate(string symbol, string interval, IReadOnlyList<Candle> candles, IReadOnlyList<IndicatorSnapshot> indicators)
    {
        if (candles.Count < 40 || indicators.Count != candles.Count) return Hold(Name, symbol, interval, candles.LastOrDefault(), "Insufficient candles for breakout.");
        var candle = candles[^1]; var last = indicators[^1];
        var recentHigh = candles.Skip(candles.Count - 21).Take(20).Max(c => c.High);
        var enoughAtr = last.Atr14.HasValue && last.Atr14.Value / candle.Close > 0.002m;
        if (last.VolumeMa.HasValue && candle.Close > recentHigh && candle.Volume >= last.VolumeMa.Value * 1.5m && enoughAtr)
            return new() { StrategyName = Name, Symbol = symbol, Interval = interval, Action = SignalAction.Buy, Price = candle.Close, Reason = "Close broke the recent 20-candle high with volume and ATR confirmation." };
        if (candle.Close < recentHigh - (last.Atr14 ?? 0))
            return new() { StrategyName = Name, Symbol = symbol, Interval = interval, Action = SignalAction.Exit, Price = candle.Close, Reason = "ATR breakout stop condition triggered." };
        return Hold(Name, symbol, interval, candle, "No breakout signal.");
    }
}

