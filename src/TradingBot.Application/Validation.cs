using TradingBot.Domain;

namespace TradingBot.Application;

public static class Validation
{
    public static readonly string[] Intervals = ["5m", "15m", "1h", "4h", "1d"];

    public static string Symbol(string? symbol)
    {
        var value = symbol?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(value) || value.Length is < 5 or > 20 || !value.All(char.IsAsciiLetterOrDigit))
            throw new ArgumentException("Enter a valid symbol, for example BTCUSDT.");
        return value;
    }

    public static void Market(string? symbol, string? interval, int limit)
    {
        Symbol(symbol);
        if (!Intervals.Contains(interval)) throw new ArgumentException("Unsupported interval. Allowed: 5m, 15m, 1h, 4h, 1d.");
        if (limit is < 1 or > 1000) throw new ArgumentException("Candle limit must be between 1 and 1000.");
    }

    public static void Risk(RiskOptions value)
    {
        if (value.MaxRiskPerTradePercent is <= 0 or > 25 || value.MaxOpenPositions is < 1 or > 100 ||
            value.MaxDailyLossPercent is <= 0 or > 100 || value.RiskRewardRatio is <= 0 or > 100)
            throw new ArgumentException("Risk must be in (0, 25]%, positions in [1, 100], daily loss in (0, 100]%, and reward ratio in (0, 100].");
    }

    public static void Order(OrderRequest value)
    {
        Symbol(value.Symbol);
        if (!Enum.IsDefined(value.Side)) throw new ArgumentException("Side must be Buy or Sell.");
        if (value.Quantity < 0) throw new ArgumentException("Quantity cannot be negative; use zero for automatic size.");
        if (value.Price is null or <= 0) throw new ArgumentException("Manual paper orders require a positive price.");
        if (value.StopLoss is <= 0 || value.TakeProfit is <= 0) throw new ArgumentException("Stop and target must be positive when supplied.");
    }

    public static void Backtest(BacktestRequest value)
    {
        Market(value.Symbol, value.Interval, 1000);
        if (value.InitialBalance <= 0) throw new ArgumentException("Initial balance must be positive.");
        if (value.FeePercent is < 0 or > 10 || value.SlippagePercent is < 0 or >= 100)
            throw new ArgumentException("Fee must be in [0, 10]% and slippage in [0, 100)%.");
        if (value.Start.HasValue && value.End.HasValue && value.Start >= value.End)
            throw new ArgumentException("Start must be before end.");
        if (value.End > DateTimeOffset.UtcNow || value.Start > DateTimeOffset.UtcNow)
            throw new ArgumentException("Backtest dates cannot be in the future.");
    }
}

public sealed class TradingConflictException(string message) : Exception(message);
public sealed class MarketDataException(string message) : Exception(message);
