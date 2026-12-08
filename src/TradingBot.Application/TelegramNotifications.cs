using TradingBot.Domain;

namespace TradingBot.Application;

public sealed class TelegramOptions
{
    public bool Enabled { get; set; }
    public string BotToken { get; set; } = "";
    public string ChatId { get; set; } = "";
    public int PollSeconds { get; set; } = 30;
    public bool IsConfigured => !string.IsNullOrWhiteSpace(BotToken) && !string.IsNullOrWhiteSpace(ChatId);
    public const string Symbol = "BTCUSDT";
    public const string Interval = "15m";

    public static bool IsValid(TelegramOptions options) =>
        (!options.Enabled || options.IsConfigured) && options.PollSeconds is >= 10 and <= 300;
}

public sealed record TelegramStatusDto(bool Enabled, bool Configured, string Symbol, string Interval, IReadOnlyList<string> Strategies);

public interface ITelegramNotifier
{
    Task SendSignalAsync(StrategySignal signal, DateTimeOffset candleClosedAt, CancellationToken cancellationToken);
}

public sealed class TelegramDeliveryException(string message, TimeSpan? retryAfter = null) : Exception(message)
{
    public TimeSpan? RetryAfter { get; } = retryAfter;
}
