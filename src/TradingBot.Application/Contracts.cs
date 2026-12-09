using TradingBot.Domain;

namespace TradingBot.Application;

public sealed record BinanceOptions
{
    public string ApiKey { get; set; } = "";
    public string ApiSecret { get; set; } = "";
    public bool UseTestnet { get; set; } = true;
    public bool MarketDataUseTestnet { get; set; }
    public bool EnableRealTrading { get; set; }
    public string MarketDataRestBaseUrl => MarketDataUseTestnet ? "https://testnet.binance.vision" : "https://data-api.binance.vision";
    public string TradingRestBaseUrl => UseTestnet ? "https://testnet.binance.vision" : "https://api.binance.com";
    public string WebSocketBaseUrl => UseTestnet ? "wss://testnet.binance.vision/ws" : "wss://stream.binance.com:9443/ws";
}

public sealed record RiskOptions
{
    public decimal MaxRiskPerTradePercent { get; set; } = 1m;
    public int MaxOpenPositions { get; set; } = 3;
    public decimal MaxDailyLossPercent { get; set; } = 3m;
    public decimal RiskRewardRatio { get; set; } = 2m;
    public bool EmergencyStop { get; set; }
}

public sealed record PaperTradingOptions
{
    public decimal InitialBalance { get; set; } = 10_000m;
    public decimal FeePercent { get; set; } = 0.1m;
    public decimal SlippagePercent { get; set; } = 0.03m;
}

public sealed record CandleDto(DateTimeOffset OpenTime, DateTimeOffset CloseTime, decimal Open, decimal High, decimal Low, decimal Close, decimal Volume, decimal QuoteVolume, int NumberOfTrades);
public sealed record TickerDto(string Symbol, decimal Price, decimal PriceChangePercent, decimal Volume);
public sealed record IndicatorPoint(DateTimeOffset Timestamp, decimal? Value);
public sealed record MacdPoint(DateTimeOffset Timestamp, decimal? Macd, decimal? Signal, decimal? Histogram);
public sealed record BollingerPoint(DateTimeOffset Timestamp, decimal? Upper, decimal? Middle, decimal? Lower);
public sealed record IndicatorResponse(IReadOnlyList<IndicatorSnapshot> Points);
public sealed record StrategyDescriptor(string Name, string Description);
public sealed record StrategyEvaluationRequest(string Symbol, string Interval, string StrategyName, int Limit = 500);
public sealed record OrderRequest(string Symbol, OrderSide Side, decimal Quantity, decimal? Price, decimal? StopLoss, decimal? TakeProfit);
public sealed record RiskDecision(bool IsAllowed, string Reason, decimal PositionSize, decimal RiskAmount, decimal? StopLoss, decimal? TakeProfit);
public sealed record BacktestRequest(string Symbol, string Interval, DateTimeOffset? Start, DateTimeOffset? End, string StrategyName, decimal InitialBalance, decimal FeePercent, decimal SlippagePercent);
public sealed record EquityPoint(DateTimeOffset Timestamp, decimal Equity);
public sealed record BacktestResult(decimal TotalReturnPercent, int NumberOfTrades, decimal WinRate, decimal? ProfitFactor, decimal MaxDrawdownPercent, decimal AverageTrade, IReadOnlyList<EquityPoint> EquityCurve, IReadOnlyList<BacktestTrade> Trades, DateTimeOffset DataStart, DateTimeOffset DataEnd, int CandleCount);
public sealed record SettingsDto(bool BinanceTestnetEnabled, bool MarketDataTestnetEnabled, bool RealTradingEnabled, bool BinanceKeysConfigured, RiskOptions Risk, string Disclaimer);

public interface IBinanceMarketDataClient
{
    Task<IReadOnlyList<string>> GetSymbolsAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<Candle>> GetCandlesAsync(string symbol, string interval, int limit, CancellationToken cancellationToken);
    Task<TickerDto> GetTickerAsync(string symbol, CancellationToken cancellationToken);
    Task<IReadOnlyList<Candle>> GetHistoricalCandlesAsync(string symbol, string interval, DateTimeOffset? start, DateTimeOffset? end, CancellationToken cancellationToken);
}

public interface IRiskSettingsService
{
    Task<RiskOptions> GetAsync(CancellationToken cancellationToken);
    Task<RiskOptions> SaveAsync(RiskOptions settings, CancellationToken cancellationToken);
}

public interface IIndicatorService
{
    IReadOnlyList<IndicatorSnapshot> Calculate(string symbol, string interval, IReadOnlyList<Candle> candles);
}

public interface ITradingStrategy
{
    string Name { get; }
    string Description { get; }
    StrategySignal Evaluate(string symbol, string interval, IReadOnlyList<Candle> candles, IReadOnlyList<IndicatorSnapshot> indicators);
}

public interface IRiskManager
{
    RiskDecision Evaluate(decimal accountBalance, int openPositions, decimal dailyPnl, decimal entryPrice, decimal? requestedStopLoss, decimal atr, OrderSide side);
}

public interface IPaperTradingService
{
    Task<PaperAccount> GetAccountAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<PaperPosition>> GetPositionsAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<PaperTrade>> GetTradesAsync(CancellationToken cancellationToken);
    Task<PaperTrade> PlaceOrderAsync(OrderRequest request, CancellationToken cancellationToken);
    Task ResetAsync(CancellationToken cancellationToken);
}

public interface IBacktestService
{
    Task<BacktestResult> RunAsync(BacktestRequest request, CancellationToken cancellationToken);
}
