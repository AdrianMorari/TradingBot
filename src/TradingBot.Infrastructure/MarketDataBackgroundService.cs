using System.Net.Http.Json;
using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TradingBot.Application;
using TradingBot.Domain;

namespace TradingBot.Infrastructure;

public sealed class MarketDataBackgroundService(IServiceProvider services, ILogger<MarketDataBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = services.CreateScope();
                var market = scope.ServiceProvider.GetRequiredService<IBinanceMarketDataClient>();
                var db = scope.ServiceProvider.GetRequiredService<TradingBotDbContext>();
                var candles = await market.GetCandlesAsync("BTCUSDT", "1h", 50, stoppingToken);
                var openTimes = candles.Select(c => c.OpenTime).ToList();
                var existing = await db.Candles
                    .Where(c => c.Symbol == "BTCUSDT" && c.Interval == "1h" && openTimes.Contains(c.OpenTime))
                    .ToListAsync(stoppingToken);
                var existingByTime = existing.ToDictionary(c => c.OpenTime);
                foreach (var candle in candles)
                {
                    if (existingByTime.TryGetValue(candle.OpenTime, out var saved))
                    {
                        saved.Close = candle.Close; saved.High = candle.High; saved.Low = candle.Low;
                        saved.Volume = candle.Volume; saved.QuoteVolume = candle.QuoteVolume;
                        saved.NumberOfTrades = candle.NumberOfTrades;
                    }
                    else db.Candles.Add(candle);
                }
                await db.SaveChangesAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogWarning(ex, "Background market data refresh failed."); }
            try { await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }
}
