using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using TradingBot.Application;
using TradingBot.Domain;

namespace TradingBot.Infrastructure;

public sealed class TelegramNotifier(HttpClient http, IOptions<TelegramOptions> options) : ITelegramNotifier
{
    public async Task SendSignalAsync(StrategySignal signal, DateTimeOffset candleClosedAt, CancellationToken ct)
    {
        var config = options.Value;
        if (!config.Enabled || !config.IsConfigured) throw new TelegramDeliveryException("Telegram alerts are not configured and enabled.");
        if (signal.Symbol != TelegramOptions.Symbol || signal.Interval != TelegramOptions.Interval || signal.StrategyName != ChartArrowSignals.Name || signal.Action is not (SignalAction.Buy or SignalAction.Sell))
            throw new ArgumentException("Telegram notifications are limited to BTCUSDT 15m chart-arrow signals.");
        var heading = signal.Action == SignalAction.Buy ? "🟢 ⬆️ BUY" : "🔴 ⬇️ SELL";
        var text = $"{heading} — BTCUSDT\nTimeframe: 15 minutes";
        try
        {
            // The Bot API token is part of its URL. This client's HTTP logging is disabled at registration.
            using var response = await http.PostAsJsonAsync($"https://api.telegram.org/bot{config.BotToken}/sendMessage",
                new { chat_id = config.ChatId, text, link_preview_options = new { is_disabled = true } }, ct);
            using var body = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            if (response.IsSuccessStatusCode && body.RootElement.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True) return;
            TimeSpan? retryAfter = null;
            if (body.RootElement.TryGetProperty("parameters", out var parameters) && parameters.TryGetProperty("retry_after", out var retry) && retry.TryGetInt32(out var seconds))
                retryAfter = TimeSpan.FromSeconds(Math.Clamp(seconds, 1, 86400));
            // Never propagate the response body, token-bearing request URL, or transport exception.
            throw new TelegramDeliveryException($"Telegram did not accept the notification (HTTP {(int)response.StatusCode}).", retryAfter);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (TelegramDeliveryException) { throw; }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or IOException or ArgumentException or InvalidOperationException)
        {
            throw new TelegramDeliveryException("Telegram notification delivery failed. Check connectivity and bot configuration.");
        }
    }
}
