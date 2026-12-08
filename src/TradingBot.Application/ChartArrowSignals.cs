using TradingBot.Domain;

namespace TradingBot.Application;

public sealed record ChartArrow(DateTimeOffset Timestamp, SignalAction Action, DateTimeOffset ConfirmedAt);

// The single source for both chart markers and Telegram alerts.
public static class ChartArrowSignals
{
    public const string Name = "ema-cross";

    public static SignalAction Evaluate(IndicatorSnapshot previous, IndicatorSnapshot current)
    {
        if (previous.Ema9 is null || previous.Ema21 is null || current.Ema9 is null || current.Ema21 is null)
            return SignalAction.Hold;
        if (previous.Ema9 <= previous.Ema21 && current.Ema9 > current.Ema21 &&
            (current.Rsi14 ?? 50m) >= 48m && (current.MacdHistogram ?? 0m) >= 0m)
            return SignalAction.Buy;
        if (previous.Ema9 >= previous.Ema21 && current.Ema9 < current.Ema21 &&
            (current.Rsi14 ?? 50m) <= 52m && (current.MacdHistogram ?? 0m) <= 0m)
            return SignalAction.Sell;
        return SignalAction.Hold;
    }

    public static IReadOnlyList<ChartArrow> Calculate(IReadOnlyList<Candle> candles,
        IReadOnlyList<IndicatorSnapshot> snapshots, DateTimeOffset now)
    {
        if (candles.Count != snapshots.Count) throw new ArgumentException("Candle and indicator counts must match.");
        var result = new List<ChartArrow>();
        for (var i = 1; i < candles.Count; i++)
        {
            if (candles[i - 1].CloseTime >= now || candles[i].CloseTime >= now) continue;
            var action = Evaluate(snapshots[i - 1], snapshots[i]);
            if (action != SignalAction.Hold) result.Add(new ChartArrow(candles[i].OpenTime, action, candles[i].CloseTime.AddMilliseconds(1)));
        }
        return result;
    }
}
