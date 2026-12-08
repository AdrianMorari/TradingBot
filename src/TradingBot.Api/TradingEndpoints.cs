using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using TradingBot.Application;
using TradingBot.Domain;
using TradingBot.Infrastructure;

namespace TradingBot.Api;

public static class TradingEndpoints
{
    public static void MapTradingEndpoints(this WebApplication app)
    {
        app.MapGet("/health", () => Results.Ok(new { status = "ok", executionMode = "paper" }));
        var api = app.MapGroup("/api");
        api.MapGet("/market/symbols", async (IBinanceMarketDataClient market, CancellationToken ct) => await market.GetSymbolsAsync(ct));
        api.MapGet("/market/candles", async (string symbol, string interval, int? limit, IBinanceMarketDataClient market, CancellationToken ct) =>
            (await market.GetCandlesAsync(symbol, interval, limit ?? 500, ct)).Select(ToDto));
        api.MapGet("/market/ticker", async (string symbol, IBinanceMarketDataClient market, CancellationToken ct) => await market.GetTickerAsync(symbol, ct));
        api.MapGet("/indicators", async (string symbol, string interval, int? limit, IBinanceMarketDataClient market, IIndicatorService indicators, CancellationToken ct) =>
            new IndicatorResponse(indicators.Calculate(Validation.Symbol(symbol), interval, await market.GetCandlesAsync(symbol, interval, limit ?? 500, ct))));
        api.MapGet("/market/snapshot", async (string symbol, string interval, int? limit, IBinanceMarketDataClient market, IIndicatorService indicators, StrategyEngine engine, CancellationToken ct) =>
        {
            symbol = Validation.Symbol(symbol);
            var candles = await market.GetCandlesAsync(symbol, interval, limit ?? 500, ct);
            var points = indicators.Calculate(symbol, interval, candles);
            var closed = candles.Where(c => c.CloseTime < DateTimeOffset.UtcNow).ToArray();
            var signal = engine.Resolve("trend-following").Evaluate(symbol, interval, closed, points.Take(closed.Length).ToArray());
            return new { candles = candles.Select(ToDto), indicators = points, markers = ChartArrowSignals.Calculate(candles, points, DateTimeOffset.UtcNow), ticker = await market.GetTickerAsync(symbol, ct), signal };
        });
        api.MapGet("/strategies", (StrategyEngine engine) => engine.GetStrategies());
        api.MapPost("/strategies/evaluate", async (StrategyEvaluationRequest request, IBinanceMarketDataClient market, IIndicatorService indicators,
            StrategyEngine engine, IHubContext<MarketHub> hub, TradingBotDbContext db, ILogger<MarketHub> logger, CancellationToken ct) =>
        {
            var strategy = engine.Resolve(request.StrategyName);
            var symbol = Validation.Symbol(request.Symbol);
            var candles = (await market.GetCandlesAsync(symbol, request.Interval, request.Limit, ct)).Where(c => c.CloseTime < DateTimeOffset.UtcNow).ToArray();
            var signal = strategy.Evaluate(symbol, request.Interval, candles, indicators.Calculate(symbol, request.Interval, candles));
            db.StrategySignals.Add(signal);
            await db.SaveChangesAsync(ct);
            await NotifyAsync(hub, "strategySignal", signal, logger);
            return signal;
        });
        api.MapPost("/backtests/run", async (BacktestRequest request, IBacktestService backtests, CancellationToken ct) => await backtests.RunAsync(request, ct));
        api.MapGet("/paper/account", async (IPaperTradingService paper, CancellationToken ct) => await paper.GetAccountAsync(ct));
        api.MapGet("/paper/positions", async (IPaperTradingService paper, CancellationToken ct) => await paper.GetPositionsAsync(ct));
        api.MapGet("/paper/trades", async (IPaperTradingService paper, CancellationToken ct) => await paper.GetTradesAsync(ct));
        api.MapPost("/paper/order", async (OrderRequest request, IPaperTradingService paper, IHubContext<MarketHub> hub, ILogger<MarketHub> logger, CancellationToken ct) =>
        {
            var trade = await paper.PlaceOrderAsync(request, ct);
            // A notification failure must not turn an already committed order into an apparent failure.
            await NotifyAsync(hub, "paperTrade", trade, logger);
            return trade;
        });
        api.MapPost("/paper/reset", async (IPaperTradingService paper, IHubContext<MarketHub> hub, ILogger<MarketHub> logger, CancellationToken ct) =>
        {
            await paper.ResetAsync(ct);
            await NotifyAsync(hub, "paperReset", new { }, logger);
            return Results.NoContent();
        });
        api.MapGet("/settings", async (IOptions<BinanceOptions> binance, IRiskSettingsService settings, CancellationToken ct) =>
            new SettingsDto(binance.Value.UseTestnet, binance.Value.MarketDataUseTestnet, false,
                !string.IsNullOrWhiteSpace(binance.Value.ApiKey) && !string.IsNullOrWhiteSpace(binance.Value.ApiSecret),
                await settings.GetAsync(ct), Constants.Disclaimer));
        api.MapGet("/notifications/telegram", (IOptions<TelegramOptions> telegram) =>
            new TelegramStatusDto(telegram.Value.Enabled, telegram.Value.IsConfigured, TelegramOptions.Symbol,
                TelegramOptions.Interval, new[] { ChartArrowSignals.Name }));
        api.MapPut("/settings", async (RiskOptions request, IRiskSettingsService settings, CancellationToken ct) => await settings.SaveAsync(request, ct));
    }

    private static CandleDto ToDto(Candle candle) => new(candle.OpenTime, candle.CloseTime, candle.Open, candle.High, candle.Low, candle.Close, candle.Volume, candle.QuoteVolume, candle.NumberOfTrades);
    private static async Task NotifyAsync<T>(IHubContext<MarketHub> hub, string name, T value, ILogger logger)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            await hub.Clients.All.SendAsync(name, value, timeout.Token);
        }
        catch (Exception ex) { logger.LogWarning(ex, "Notification {Event} failed after commit", name); }
    }
}

public sealed class MarketHub : Hub;
public static class Constants
{
    public const string Disclaimer = "This application is for educational and research purposes only. It does not provide financial advice. Crypto trading is risky and can result in loss of capital. Execution is simulated paper trading only.";
}
