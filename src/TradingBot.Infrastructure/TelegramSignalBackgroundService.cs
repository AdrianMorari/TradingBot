using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TradingBot.Application;

namespace TradingBot.Infrastructure;

public sealed class TelegramSignalBackgroundService(IServiceScopeFactory scopes, IOptions<TelegramOptions> options,
    ILogger<TelegramSignalBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled) return;
        while (!stoppingToken.IsCancellationRequested)
        {
            var delay = TimeSpan.FromSeconds(options.Value.PollSeconds);
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<TelegramSignalMonitor>().CheckAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (TelegramDeliveryException ex)
            {
                // This exception is deliberately sanitized by the sender; no token-bearing URLs are logged.
                logger.LogWarning("{Message}", ex.Message);
                if (ex.RetryAfter.HasValue) delay = TimeSpan.FromSeconds(Math.Max(delay.TotalSeconds, ex.RetryAfter.Value.TotalSeconds));
            }
            catch (Exception ex) { logger.LogWarning(ex, "BTCUSDT 15m Telegram signal check failed"); }
            try { await Task.Delay(delay, stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }
}
