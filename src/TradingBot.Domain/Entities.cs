namespace TradingBot.Domain;

public enum OrderSide { Buy, Sell }
public enum OrderType { Market, Limit }
public enum SignalAction { Hold, Buy, Sell, Exit }
public enum TradeMode { Paper, Real }

public sealed class Candle
{
    public long Id { get; set; }
    public string Symbol { get; set; } = "";
    public string Interval { get; set; } = "";
    public DateTimeOffset OpenTime { get; set; }
    public DateTimeOffset CloseTime { get; set; }
    public decimal Open { get; set; }
    public decimal High { get; set; }
    public decimal Low { get; set; }
    public decimal Close { get; set; }
    public decimal Volume { get; set; }
    public decimal QuoteVolume { get; set; }
    public int NumberOfTrades { get; set; }
}

public sealed class IndicatorSnapshot
{
    public long Id { get; set; }
    public string Symbol { get; set; } = "";
    public string Interval { get; set; } = "";
    public DateTimeOffset Timestamp { get; set; }
    public decimal? Ema9 { get; set; }
    public decimal? Ema21 { get; set; }
    public decimal? Ema50 { get; set; }
    public decimal? Ema200 { get; set; }
    public decimal? Rsi14 { get; set; }
    public decimal? Macd { get; set; }
    public decimal? MacdSignal { get; set; }
    public decimal? MacdHistogram { get; set; }
    public decimal? BollingerUpper { get; set; }
    public decimal? BollingerMiddle { get; set; }
    public decimal? BollingerLower { get; set; }
    public decimal? Atr14 { get; set; }
    public decimal? Vwap { get; set; }
    public decimal? VolumeMa { get; set; }
    public decimal? StochRsi { get; set; }
}

public sealed class StrategySignal
{
    public long Id { get; set; }
    public string StrategyName { get; set; } = "";
    public string Symbol { get; set; } = "";
    public string Interval { get; set; } = "";
    public SignalAction Action { get; set; }
    public decimal Price { get; set; }
    public string Reason { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class PaperAccount
{
    public long Id { get; set; }
    public decimal InitialBalance { get; set; } = 10_000m;
    public decimal CashBalance { get; set; } = 10_000m;
    public decimal Equity { get; set; } = 10_000m;
    public decimal MaxEquity { get; set; } = 10_000m;
    public decimal DailyRealizedPnl { get; set; }
    public DateOnly DailyPnlDate { get; set; } = DateOnly.FromDateTime(DateTime.UtcNow);
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class PaperPosition
{
    public long Id { get; set; }
    public string Symbol { get; set; } = "";
    public decimal Quantity { get; set; }
    public decimal EntryPrice { get; set; }
    public decimal EntryFeeRemaining { get; set; }
    public decimal? StopLoss { get; set; }
    public decimal? TakeProfit { get; set; }
    public DateTimeOffset OpenedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class PaperTrade
{
    public long Id { get; set; }
    public string Symbol { get; set; } = "";
    public OrderSide Side { get; set; }
    public decimal Quantity { get; set; }
    public decimal Price { get; set; }
    public decimal Fee { get; set; }
    public decimal Slippage { get; set; }
    public decimal RealizedPnl { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class BacktestRun
{
    public long Id { get; set; }
    public string StrategyName { get; set; } = "";
    public string Symbol { get; set; } = "";
    public string Interval { get; set; } = "";
    public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.UtcNow;
    public decimal TotalReturnPercent { get; set; }
    public int NumberOfTrades { get; set; }
    public decimal WinRate { get; set; }
    public decimal ProfitFactor { get; set; }
    public decimal MaxDrawdownPercent { get; set; }
    public decimal AverageTrade { get; set; }
    public List<BacktestTrade> Trades { get; set; } = [];
}

public sealed class BacktestTrade
{
    public long Id { get; set; }
    public long BacktestRunId { get; set; }
    public string Symbol { get; set; } = "";
    public OrderSide Side { get; set; }
    public decimal Quantity { get; set; }
    public decimal EntryPrice { get; set; }
    public decimal ExitPrice { get; set; }
    public decimal Pnl { get; set; }
    public DateTimeOffset OpenedAt { get; set; }
    public DateTimeOffset ClosedAt { get; set; }
}

public sealed class AppSetting
{
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
}

public sealed class AuditLog
{
    public long Id { get; set; }
    public TradeMode Mode { get; set; }
    public string Action { get; set; } = "";
    public string Symbol { get; set; } = "";
    public string Details { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
