using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TradingBot.Application;
using TradingBot.Domain;

namespace TradingBot.Infrastructure;

public sealed class TelegramSignalMonitor(TradingBotDbContext db, IBinanceMarketDataClient market,
    IIndicatorService indicators, ITelegramNotifier notifier,
    IOptions<TelegramOptions> options, TimeProvider clock, IOptions<BinanceOptions> binance)
{
    private sealed record Checkpoint(long OpenTimeMs);

    public async Task CheckAsync(CancellationToken ct)
    {
        var config = options.Value;
        if (!config.Enabled || !config.IsConfigured) return;
        var now = clock.GetUtcNow();
        var feed = (await market.GetCandlesAsync(TelegramOptions.Symbol, TelegramOptions.Interval, 500, ct))
            .OrderBy(c => c.OpenTime).ToArray();
        var candles = feed.Where(c => c.CloseTime < now).ToArray();
        if (candles.Length < 2 || now - candles[^1].CloseTime > TimeSpan.FromMinutes(30)) return;
        var latestOpenTime = candles[^1].OpenTime.ToUnixTimeMilliseconds();
        var identity = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(config.BotToken + ":" + config.ChatId + ":" + binance.Value.MarketDataRestBaseUrl)))[..32];
        // A new namespace baselines this rule change without replaying old strategy exits or old arrows.
        var key = $"telegram:15m:chart-arrows-v1:{identity}";
        var saved = await db.AppSettings.SingleOrDefaultAsync(s => s.Key == key, ct);
        if (saved is null)
        {
            db.AppSettings.Add(new AppSetting { Key = key, Value = JsonSerializer.Serialize(new Checkpoint(latestOpenTime)) });
            await db.SaveChangesAsync(ct);
            return;
        }
        var previous = JsonSerializer.Deserialize<Checkpoint>(saved.Value)
            ?? throw new InvalidOperationException("Telegram chart-arrow checkpoint is invalid.");
        if (previous.OpenTimeMs >= latestOpenTime) return;
        var snapshots = indicators.Calculate(TelegramOptions.Symbol, TelegramOptions.Interval, feed);
        var arrows = ChartArrowSignals.Calculate(feed, snapshots, now).ToDictionary(a => a.Timestamp);
        // Process new candles in order. A short outage may span more than one candle;
        // only arrows from the last 30 minutes are eligible for delivery.
        foreach (var candle in candles.Where(c => c.OpenTime.ToUnixTimeMilliseconds() > previous.OpenTimeMs))
        {
            if (now - candle.CloseTime <= TimeSpan.FromMinutes(30) && arrows.TryGetValue(candle.OpenTime, out var arrow))
            {
                var signal = new StrategySignal
                {
                    Symbol = TelegramOptions.Symbol, Interval = TelegramOptions.Interval,
                    StrategyName = ChartArrowSignals.Name, Action = arrow.Action, Price = candle.Close,
                    CreatedAt = candle.CloseTime,
                    Reason = arrow.Action == SignalAction.Buy ? "Confirmed green EMA crossover arrow." : "Confirmed red EMA crossover arrow."
                };
                await notifier.SendSignalAsync(signal, candle.CloseTime, ct);
            }
            // Deduplicate by candle, not by a strategy's persistent Buy/Sell/Exit state.
            // Failed delivery never reaches this checkpoint; the next poll retries it.
            saved.Value = JsonSerializer.Serialize(new Checkpoint(candle.OpenTime.ToUnixTimeMilliseconds()));
            await db.SaveChangesAsync(ct);
        }
    }
}
