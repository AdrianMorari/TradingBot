using TradingBot.Domain;

namespace TradingBot.Application.Indicators;

public sealed class IndicatorService : IIndicatorService
{
    public IReadOnlyList<IndicatorSnapshot> Calculate(string symbol, string interval, IReadOnlyList<Candle> candles)
    {
        var ordered = candles.OrderBy(c => c.OpenTime).ToList();
        var ema9 = Ema(ordered, 9);
        var ema21 = Ema(ordered, 21);
        var ema50 = Ema(ordered, 50);
        var ema200 = Ema(ordered, 200);
        var rsi = Rsi(ordered, 14);
        var macd = Macd(ordered);
        var bands = Bollinger(ordered, 20, 2m);
        var atr = Atr(ordered, 14);
        var vwap = Vwap(ordered);
        var volumeMa = Sma(ordered.Select(c => c.Volume).ToList(), 20);
        var stochRsi = StochRsi(rsi, 14);

        return ordered.Select((c, i) => new IndicatorSnapshot
        {
            Symbol = symbol.ToUpperInvariant(),
            Interval = interval,
            Timestamp = c.OpenTime,
            Ema9 = ema9[i],
            Ema21 = ema21[i],
            Ema50 = ema50[i],
            Ema200 = ema200[i],
            Rsi14 = rsi[i],
            Macd = macd[i].Macd,
            MacdSignal = macd[i].Signal,
            MacdHistogram = macd[i].Histogram,
            BollingerUpper = bands[i].Upper,
            BollingerMiddle = bands[i].Middle,
            BollingerLower = bands[i].Lower,
            Atr14 = atr[i],
            Vwap = vwap[i],
            VolumeMa = volumeMa[i],
            StochRsi = stochRsi[i]
        }).ToList();
    }

    public static List<decimal?> Sma(IReadOnlyList<decimal> values, int period)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(period);
        var result = Enumerable.Repeat<decimal?>(null, values.Count).ToList();
        decimal sum = 0;
        for (var i = 0; i < values.Count; i++)
        {
            sum += values[i];
            if (i >= period) sum -= values[i - period];
            if (i >= period - 1) result[i] = sum / period;
        }
        return result;
    }

    public static List<decimal?> Ema(IReadOnlyList<Candle> candles, int period)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(period);
        var closes = candles.Select(c => c.Close).ToList();
        var result = Enumerable.Repeat<decimal?>(null, closes.Count).ToList();
        if (closes.Count < period) return result;
        var multiplier = 2m / (period + 1);
        var ema = closes.Take(period).Average();
        result[period - 1] = ema;
        for (var i = period; i < closes.Count; i++)
        {
            ema = ((closes[i] - ema) * multiplier) + ema;
            result[i] = ema;
        }
        return result;
    }

    public static List<decimal?> Rsi(IReadOnlyList<Candle> candles, int period)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(period);
        var result = Enumerable.Repeat<decimal?>(null, candles.Count).ToList();
        if (candles.Count <= period) return result;
        decimal gains = 0, losses = 0;
        for (var i = 1; i <= period; i++)
        {
            var change = candles[i].Close - candles[i - 1].Close;
            if (change >= 0) gains += change; else losses -= change;
        }
        var avgGain = gains / period;
        var avgLoss = losses / period;
        result[period] = ToRsi(avgGain, avgLoss);
        for (var i = period + 1; i < candles.Count; i++)
        {
            var change = candles[i].Close - candles[i - 1].Close;
            var gain = Math.Max(change, 0);
            var loss = Math.Max(-change, 0);
            avgGain = ((avgGain * (period - 1)) + gain) / period;
            avgLoss = ((avgLoss * (period - 1)) + loss) / period;
            result[i] = ToRsi(avgGain, avgLoss);
        }
        return result;
    }

    private static decimal ToRsi(decimal avgGain, decimal avgLoss) => avgLoss == 0 ? (avgGain == 0 ? 50m : 100m) : 100m - (100m / (1m + (avgGain / avgLoss)));

    public static List<(decimal? Macd, decimal? Signal, decimal? Histogram)> Macd(IReadOnlyList<Candle> candles)
    {
        var ema12 = Ema(candles, 12);
        var ema26 = Ema(candles, 26);
        var macdValues = ema12.Zip(ema26, (fast, slow) => fast.HasValue && slow.HasValue ? fast - slow : null).ToList();
        var signal = EmaFromNullable(macdValues, 9);
        return macdValues.Select((m, i) => (m, signal[i], m.HasValue && signal[i].HasValue ? m - signal[i] : null)).ToList();
    }

    private static List<decimal?> EmaFromNullable(IReadOnlyList<decimal?> values, int period)
    {
        var result = Enumerable.Repeat<decimal?>(null, values.Count).ToList();
        var seeded = values.Select((v, i) => (v, i)).Where(x => x.v.HasValue).ToList();
        if (seeded.Count < period) return result;
        var multiplier = 2m / (period + 1);
        var ema = seeded.Take(period).Average(x => x.v!.Value);
        result[seeded[period - 1].i] = ema;
        foreach (var item in seeded.Skip(period))
        {
            ema = ((item.v!.Value - ema) * multiplier) + ema;
            result[item.i] = ema;
        }
        return result;
    }

    public static List<(decimal? Upper, decimal? Middle, decimal? Lower)> Bollinger(IReadOnlyList<Candle> candles, int period, decimal stdDev)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(period);
        var closes = candles.Select(c => c.Close).ToList();
        var result = Enumerable.Repeat<(decimal?, decimal?, decimal?)>((null, null, null), closes.Count).ToList();
        for (var i = period - 1; i < closes.Count; i++)
        {
            var window = closes.Skip(i - period + 1).Take(period).ToList();
            var avg = window.Average();
            var variance = window.Average(v => (v - avg) * (v - avg));
            var sd = (decimal)Math.Sqrt((double)variance);
            result[i] = (avg + (sd * stdDev), avg, avg - (sd * stdDev));
        }
        return result;
    }

    public static List<decimal?> Atr(IReadOnlyList<Candle> candles, int period)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(period);
        var result = Enumerable.Repeat<decimal?>(null, candles.Count).ToList();
        if (candles.Count < period) return result;
        var tr = new List<decimal> { candles[0].High - candles[0].Low };
        for (var i = 1; i < candles.Count; i++)
        {
            var a = candles[i].High - candles[i].Low;
            var b = Math.Abs(candles[i].High - candles[i - 1].Close);
            var c = Math.Abs(candles[i].Low - candles[i - 1].Close);
            tr.Add(Math.Max(a, Math.Max(b, c)));
        }
        var atr = tr.Take(period).Average();
        result[period - 1] = atr;
        for (var i = period; i < tr.Count; i++)
        {
            atr = ((atr * (period - 1)) + tr[i]) / period;
            result[i] = atr;
        }
        return result;
    }

    public static List<decimal?> Vwap(IReadOnlyList<Candle> candles)
    {
        var result = new List<decimal?>(candles.Count);
        decimal pv = 0, volume = 0;
        foreach (var candle in candles)
        {
            var typical = (candle.High + candle.Low + candle.Close) / 3m;
            pv += typical * candle.Volume;
            volume += candle.Volume;
            result.Add(volume <= 0 ? null : pv / volume);
        }
        return result;
    }

    public static List<decimal?> StochRsi(IReadOnlyList<decimal?> rsi, int period)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(period);
        var result = Enumerable.Repeat<decimal?>(null, rsi.Count).ToList();
        for (var i = period - 1; i < rsi.Count; i++)
        {
            var window = rsi.Skip(i - period + 1).Take(period).Where(v => v.HasValue).Select(v => v!.Value).ToList();
            if (window.Count < period) continue;
            var min = window.Min();
            var max = window.Max();
            result[i] = max == min ? 0m : ((rsi[i]!.Value - min) / (max - min)) * 100m;
        }
        return result;
    }
}
