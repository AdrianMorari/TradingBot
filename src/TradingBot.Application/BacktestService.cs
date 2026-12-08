using TradingBot.Domain;

namespace TradingBot.Application;

public sealed class BacktestService(IBinanceMarketDataClient market, IIndicatorService indicators, StrategyEngine engine) : IBacktestService
{
    public async Task<BacktestResult> RunAsync(BacktestRequest request, CancellationToken cancellationToken)
    {
        Validation.Backtest(request);
        var symbol = Validation.Symbol(request.Symbol);
        var strategy = engine.Resolve(request.StrategyName);
        var candles = (await market.GetHistoricalCandlesAsync(symbol, request.Interval, request.Start, request.End, cancellationToken))
            .Where(c => c.CloseTime < DateTimeOffset.UtcNow && (!request.End.HasValue || c.CloseTime <= request.End))
            .OrderBy(c => c.OpenTime).ToArray();
        // Indicators are causal: compute once, then expose only each historical prefix to the strategy.
        var snapshots = indicators.Calculate(symbol, request.Interval, candles).ToArray();
        var startIndex = Array.FindIndex(candles, c => !request.Start.HasValue || c.OpenTime >= request.Start);
        if (startIndex < 0) throw new ArgumentException("No closed candles in the requested trading period.");
        var first = Math.Max(220, startIndex);
        if (first >= candles.Length - 1) throw new ArgumentException("Not enough closed candles: choose a range with at least 220 warmup candles and two trading candles.");
        var cash = request.InitialBalance;
        var quantity = 0m;
        var entry = 0m;
        var entryFee = 0m;
        var openedAt = DateTimeOffset.MinValue;
        var trades = new List<BacktestTrade>();
        var curve = new List<EquityPoint> { new(candles[first].OpenTime, cash) };
        var feeRate = request.FeePercent / 100m;
        var slippage = request.SlippagePercent / 100m;

        void Close(decimal referencePrice, DateTimeOffset timestamp)
        {
            var exit = referencePrice * (1 - slippage);
            var proceeds = quantity * exit;
            var exitFee = proceeds * feeRate;
            var pnl = quantity * (exit - entry) - entryFee - exitFee;
            cash += proceeds - exitFee;
            trades.Add(new BacktestTrade { Symbol = symbol, Side = OrderSide.Sell, Quantity = quantity,
                EntryPrice = entry, ExitPrice = exit, Pnl = pnl, OpenedAt = openedAt, ClosedAt = timestamp });
            quantity = 0;
        }

        for (var i = first; i < candles.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // The previous closed candle generates the signal; execution is at the next candle's open.
            var signal = strategy.Evaluate(symbol, request.Interval,
                new ArraySegment<Candle>(candles, 0, i), new ArraySegment<IndicatorSnapshot>(snapshots, 0, i));
            if (quantity == 0 && signal.Action == SignalAction.Buy)
            {
                entry = candles[i].Open * (1 + slippage);
                if (entry <= 0) throw new MarketDataException("Market data contains a nonpositive execution price.");
                quantity = cash * 0.25m / (entry * (1 + feeRate));
                entryFee = quantity * entry * feeRate;
                cash -= quantity * entry + entryFee;
                openedAt = candles[i].OpenTime;
            }
            else if (quantity > 0 && signal.Action is SignalAction.Sell or SignalAction.Exit)
                Close(candles[i].Open, candles[i].OpenTime);

            if (i == candles.Length - 1 && quantity > 0) Close(candles[i].Close, candles[i].CloseTime);
            curve.Add(new EquityPoint(candles[i].CloseTime, cash + quantity * candles[i].Close));
        }
        var gains = trades.Where(t => t.Pnl > 0).Sum(t => t.Pnl);
        var losses = -trades.Where(t => t.Pnl < 0).Sum(t => t.Pnl);
        decimal peak = request.InitialBalance, drawdown = 0;
        foreach (var point in curve)
        {
            peak = Math.Max(peak, point.Equity);
            drawdown = Math.Max(drawdown, (peak - point.Equity) / peak * 100m);
        }
        return new BacktestResult((cash / request.InitialBalance - 1) * 100m, trades.Count,
            trades.Count == 0 ? 0 : trades.Count(t => t.Pnl > 0) * 100m / trades.Count,
            losses == 0 ? null : gains / losses, drawdown, trades.Count == 0 ? 0 : trades.Average(t => t.Pnl),
            curve, trades, candles[first].OpenTime, candles[^1].CloseTime, candles.Length);
    }
}
