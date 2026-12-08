using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TradingBot.Domain;

namespace TradingBot.Application;

public sealed class RiskManager(IOptions<RiskOptions> options) : IRiskManager
{
    private readonly RiskOptions _options = options.Value;

    public RiskDecision Evaluate(decimal accountBalance, int openPositions, decimal dailyPnl, decimal entryPrice, decimal? requestedStopLoss, decimal atr, OrderSide side)
    {
        Validation.Risk(_options);
        if (!Enum.IsDefined(side)) return new(false, "Invalid order side.", 0, 0, null, null);
        if (_options.EmergencyStop) return new(false, "Emergency stop is enabled.", 0, 0, null, null);
        if (accountBalance <= 0) return new(false, "Account balance must be positive.", 0, 0, null, null);
        if (openPositions >= _options.MaxOpenPositions) return new(false, "Maximum open positions reached.", 0, 0, null, null);
        if (dailyPnl <= -(accountBalance * _options.MaxDailyLossPercent / 100m)) return new(false, "Maximum daily loss reached.", 0, 0, null, null);

        var fallbackDistance = atr > 0 ? atr * 2m : 0m;
        var stopLoss = requestedStopLoss ?? (side == OrderSide.Buy ? entryPrice - fallbackDistance : entryPrice + fallbackDistance);
        if (entryPrice <= 0 || stopLoss <= 0) return new(false, "Entry price and stop loss must be positive.", 0, 0, null, null);
        if ((side == OrderSide.Buy && stopLoss >= entryPrice) || (side == OrderSide.Sell && stopLoss <= entryPrice))
            return new(false, "Stop loss must be below a buy entry or above a sell entry.", 0, 0, stopLoss, null);

        var stopDistance = Math.Abs(entryPrice - stopLoss);
        if (stopDistance <= 0) return new(false, "Stop loss distance is invalid.", 0, 0, stopLoss, null);

        var riskAmount = accountBalance * _options.MaxRiskPerTradePercent / 100m;
        var quantity = riskAmount / stopDistance;
        var maxNotional = accountBalance * 0.25m;
        quantity = Math.Min(quantity, maxNotional / entryPrice);
        if (quantity <= 0) return new(false, "Calculated position size is zero or negative.", 0, riskAmount, stopLoss, null);

        var takeProfitDistance = stopDistance * _options.RiskRewardRatio;
        var takeProfit = side == OrderSide.Buy ? entryPrice + takeProfitDistance : entryPrice - takeProfitDistance;
        quantity = decimal.Floor(quantity * 100_000_000m) / 100_000_000m;
        if (quantity <= 0 || takeProfit <= 0) return new(false, "Calculated size or target is invalid.", 0, 0, stopLoss, null);
        return new(true, "Risk checks passed.", quantity, quantity * stopDistance, stopLoss, takeProfit);
    }
}

