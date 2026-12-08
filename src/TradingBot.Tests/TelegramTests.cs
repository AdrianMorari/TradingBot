using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TradingBot.Application;
using TradingBot.Domain;
using TradingBot.Infrastructure;

namespace TradingBot.Tests;

public sealed class TelegramTests
{
    [Fact]
    public async Task NotifiesOnlyNewClosedArrowsIncludingAnotherBuyAfterFilteredCross()
    {
        await using var fixture = await PaperFixture.CreateAsync();
        var candles = MakeCandles(fixture.Clock.Now);
        var indicators = new IndicatorFeed();
        var sender = new RecordingSender();
        var monitor = Monitor(fixture, candles, indicators, sender);
        await monitor.CheckAsync(default); // Baseline, no historic messages.
        var open = Next(candles[^1]); candles.Add(open);
        indicators.Set(open, 101); // Green crossover on an unfinished candle.
        await monitor.CheckAsync(default);
        Assert.Empty(sender.Signals);
        fixture.Clock.Now = fixture.Clock.Now.AddMinutes(15);
        await monitor.CheckAsync(default);
        await monitor.CheckAsync(default);
        Assert.Single(sender.Signals);
        AddClosed(fixture, candles); indicators.Set(candles[^1], 102); // Still above, no new arrow.
        await monitor.CheckAsync(default);
        Assert.Single(sender.Signals);
        AddClosed(fixture, candles); indicators.Set(candles[^1], 99, rsi: 60); // Down cross fails red-arrow confirmation.
        await monitor.CheckAsync(default);
        Assert.Single(sender.Signals);
        AddClosed(fixture, candles); indicators.Set(candles[^1], 101); // A distinct new green arrow.
        await monitor.CheckAsync(default);
        Assert.Equal(2, sender.Signals.Count);
        AddClosed(fixture, candles); indicators.Set(candles[^1], 99);
        await monitor.CheckAsync(default);
        await monitor.CheckAsync(default);
        Assert.Equal(new[] { SignalAction.Buy, SignalAction.Buy, SignalAction.Sell }, sender.Signals.Select(s => s.Action));
        Assert.All(sender.Signals, s => { Assert.Equal("BTCUSDT", s.Symbol); Assert.Equal("15m", s.Interval); Assert.Equal("ema-cross", s.StrategyName); });
    }

    [Fact]
    public async Task EveryNewChartArrowMatchesOneNotificationWithRealIndicatorsAndLiveCandle()
    {
        await using var fixture = await PaperFixture.CreateAsync();
        var candles = MakeCandles(fixture.Clock.Now);
        var indicators = new TradingBot.Application.Indicators.IndicatorService();
        var sender = new RecordingSender();
        var monitor = new TelegramSignalMonitor(fixture.Db, new FakeMarket(candles), indicators,
            sender, Config(), fixture.Clock, Options.Create(new BinanceOptions()));
        await monitor.CheckAsync(default);
        var expected = new List<(SignalAction Action, DateTimeOffset ClosedAt)>();
        for (var i = 0; i < 64; i++)
        {
            AddClosed(fixture, candles);
            var closed = candles[^1];
            closed.Close = 101m + (decimal)Math.Sin(i * Math.PI / 12) * 20m;
            closed.High = Math.Max(closed.Open, closed.Close) + 1;
            closed.Low = Math.Min(closed.Open, closed.Close) - 1;
            // The chart includes the live candle. Its price must not create a Telegram arrow.
            var forming = Next(closed);
            forming.Close = i % 2 == 0 ? 1000 : 1;
            candles.Add(forming);
            var points = indicators.Calculate("BTCUSDT", "15m", candles);
            var arrows = ChartArrowSignals.Calculate(candles, points, fixture.Clock.Now);
            var arrow = arrows.SingleOrDefault(a => a.Timestamp == closed.OpenTime);
            if (arrow is not null) expected.Add((arrow.Action, closed.CloseTime));
            await monitor.CheckAsync(default);
            await monitor.CheckAsync(default); // Refresh/poll must not repeat an arrow.
            Assert.Equal(expected, sender.Signals.Select(s => (s.Action, s.CreatedAt)).ToList());
            candles.RemoveAt(candles.Count - 1);
        }
        Assert.Contains(expected, s => s.Action == SignalAction.Buy);
        Assert.Contains(expected, s => s.Action == SignalAction.Sell);
    }

    [Fact]
    public async Task StrategyExitWithoutRedChartArrowNeverSendsSell()
    {
        await using var fixture = await PaperFixture.CreateAsync();
        var candles = MakeCandles(fixture.Clock.Now);
        var indicators = new IndicatorFeed();
        var sender = new RecordingSender();
        var monitor = Monitor(fixture, candles, indicators, sender);
        await monitor.CheckAsync(default);
        AddClosed(fixture, candles);
        indicators.Set(candles[^1], 100, rsi: 80, ema50: 200);
        var snapshots = indicators.Calculate("BTCUSDT", "15m", candles);
        Assert.Equal(SignalAction.Exit, new TrendFollowingStrategy().Evaluate("BTCUSDT", "15m", candles, snapshots).Action);
        await monitor.CheckAsync(default);
        Assert.Empty(sender.Signals);
        AddClosed(fixture, candles); indicators.Set(candles[^1], 101, rsi: 80, ema50: 200);
        Assert.Equal(SignalAction.Exit, new TrendFollowingStrategy().Evaluate("BTCUSDT", "15m", candles, indicators.Calculate("BTCUSDT", "15m", candles)).Action);
        await monitor.CheckAsync(default);
        Assert.Equal(SignalAction.Buy, Assert.Single(sender.Signals).Action);
    }

    [Fact]
    public async Task CheckpointSurvivesNewScopeWithoutReplayingArrow()
    {
        await using var fixture = await PaperFixture.CreateAsync();
        var candles = MakeCandles(fixture.Clock.Now);
        var indicators = new IndicatorFeed();
        indicators.Set(candles[^1], 101); // Existing green arrow: don't send it on activation.
        var sender = new RecordingSender();
        await Monitor(fixture, candles, indicators, sender).CheckAsync(default);
        Assert.Empty(sender.Signals);
        await using var db = new TradingBotDbContext(new DbContextOptionsBuilder<TradingBotDbContext>().UseSqlite(fixture.Db.Database.GetDbConnection()).Options);
        var restarted = new TelegramSignalMonitor(db, new FakeMarket(candles), indicators, sender, Config(), fixture.Clock, Options.Create(new BinanceOptions()));
        await restarted.CheckAsync(default);
        Assert.Empty(sender.Signals);
        AddClosed(fixture, candles); indicators.Set(candles[^1], 99);
        await restarted.CheckAsync(default);
        Assert.Equal(SignalAction.Sell, Assert.Single(sender.Signals).Action);
    }

    [Fact]
    public async Task FailedDeliveryDoesNotAdvanceCheckpointAndNextPollRetries()
    {
        await using var fixture = await PaperFixture.CreateAsync();
        var candles = MakeCandles(fixture.Clock.Now);
        var indicators = new IndicatorFeed();
        var sender = new RecordingSender();
        var monitor = Monitor(fixture, candles, indicators, sender);
        await monitor.CheckAsync(default);
        AddClosed(fixture, candles); indicators.Set(candles[^1], 101);
        sender.Fail = true;
        await Assert.ThrowsAsync<TelegramDeliveryException>(() => monitor.CheckAsync(default));
        sender.Fail = false;
        await monitor.CheckAsync(default);
        await monitor.CheckAsync(default);
        Assert.Single(sender.Signals);
    }

    [Fact]
    public async Task ProcessesFreshArrowsInOrderAfterShortOutage()
    {
        await using var fixture = await PaperFixture.CreateAsync();
        var candles = MakeCandles(fixture.Clock.Now);
        var indicators = new IndicatorFeed();
        var sender = new RecordingSender();
        var monitor = Monitor(fixture, candles, indicators, sender);
        await monitor.CheckAsync(default);
        AddClosed(fixture, candles); indicators.Set(candles[^1], 101);
        AddClosed(fixture, candles); indicators.Set(candles[^1], 99);
        await monitor.CheckAsync(default);
        Assert.Equal(new[] { SignalAction.Buy, SignalAction.Sell }, sender.Signals.Select(s => s.Action));
    }

    [Fact]
    public async Task DisabledOrStaleFeedDoesNotSendOrCreateCheckpoint()
    {
        await using var fixture = await PaperFixture.CreateAsync();
        var sender = new RecordingSender();
        await Monitor(fixture, MakeCandles(fixture.Clock.Now.AddHours(-1)), new IndicatorFeed(), sender).CheckAsync(default);
        var disabled = new TelegramSignalMonitor(fixture.Db, new FakeMarket(MakeCandles(fixture.Clock.Now)), new IndicatorFeed(),
            sender, Options.Create(new TelegramOptions()), fixture.Clock, Options.Create(new BinanceOptions()));
        await disabled.CheckAsync(default);
        Assert.Empty(await fixture.Db.AppSettings.ToListAsync());
        Assert.Empty(sender.Signals);
    }

    [Theory]
    [InlineData(SignalAction.Buy, "🟢 ⬆️ BUY — BTCUSDT\nTimeframe: 15 minutes")]
    [InlineData(SignalAction.Sell, "🔴 ⬇️ SELL — BTCUSDT\nTimeframe: 15 minutes")]
    public async Task SenderUsesSendMessageAndPlainTextWithoutReadingTelegramUpdates(SignalAction action, string expected)
    {
        string? path = null, payload = null;
        var handler = new Handler(async request =>
        {
            path = request.RequestUri!.AbsolutePath;
            payload = await request.Content!.ReadAsStringAsync();
            Assert.Equal(HttpMethod.Post, request.Method);
            return Json(HttpStatusCode.OK, "{\"ok\":true,\"result\":{\"message_id\":1}}");
        });
        var sender = new TelegramNotifier(new HttpClient(handler), Config());
        var signal = Signal();
        signal.Action = action;
        await sender.SendSignalAsync(signal, DateTimeOffset.Parse("2026-01-01T12:14:59Z"), default);
        Assert.EndsWith("/sendMessage", path);
        using var json = JsonDocument.Parse(payload!);
        Assert.Equal("12345", json.RootElement.GetProperty("chat_id").GetString());
        var text = json.RootElement.GetProperty("text").GetString()!;
        Assert.Equal(expected, text);
        Assert.False(json.RootElement.TryGetProperty("parse_mode", out _));
    }

    [Fact]
    public async Task SenderSanitizesTransportErrorsAndHonorsRetryAfter()
    {
        const string secret = "123456:secret-token-never-log";
        var config = Config(); config.Value.BotToken = secret;
        var transport = new TelegramNotifier(new HttpClient(new Handler(_ => throw new HttpRequestException("https://api.telegram.org/bot" + secret))), config);
        var error = await Assert.ThrowsAsync<TelegramDeliveryException>(() => transport.SendSignalAsync(Signal(), DateTimeOffset.UtcNow, default));
        Assert.DoesNotContain(secret, error.ToString());
        Assert.Null(error.InnerException);
        var rateLimited = new TelegramNotifier(new HttpClient(new Handler(_ => Task.FromResult(Json(HttpStatusCode.TooManyRequests,
            "{\"ok\":false,\"description\":\"private details\",\"parameters\":{\"retry_after\":90}}")))), config);
        var limit = await Assert.ThrowsAsync<TelegramDeliveryException>(() => rateLimited.SendSignalAsync(Signal(), DateTimeOffset.UtcNow, default));
        Assert.Equal(TimeSpan.FromSeconds(90), limit.RetryAfter);
        Assert.DoesNotContain("private details", limit.Message);
    }

    [Fact]
    public async Task SenderRejectsOtherPairsTimeframesAndHold()
    {
        var sender = new TelegramNotifier(new HttpClient(new Handler(_ => throw new Exception("Must not send"))), Config());
        var signal = Signal(); signal.Symbol = "ETHUSDT";
        await Assert.ThrowsAsync<ArgumentException>(() => sender.SendSignalAsync(signal, DateTimeOffset.UtcNow, default));
        signal = Signal(); signal.Interval = "1h";
        await Assert.ThrowsAsync<ArgumentException>(() => sender.SendSignalAsync(signal, DateTimeOffset.UtcNow, default));
        signal = Signal(); signal.StrategyName = "trend-following";
        await Assert.ThrowsAsync<ArgumentException>(() => sender.SendSignalAsync(signal, DateTimeOffset.UtcNow, default));
        signal = Signal(); signal.Action = SignalAction.Exit;
        await Assert.ThrowsAsync<ArgumentException>(() => sender.SendSignalAsync(signal, DateTimeOffset.UtcNow, default));
        signal = Signal(); signal.Action = SignalAction.Hold;
        await Assert.ThrowsAsync<ArgumentException>(() => sender.SendSignalAsync(signal, DateTimeOffset.UtcNow, default));
    }

    [Fact]
    public void EnabledConfigurationRequiresCredentialsAndValidPolling()
    {
        Assert.True(TelegramOptions.IsValid(new TelegramOptions()));
        Assert.False(TelegramOptions.IsValid(new TelegramOptions { Enabled = true }));
        Assert.False(TelegramOptions.IsValid(new TelegramOptions { PollSeconds = 1 }));
        Assert.True(TelegramOptions.IsValid(Config().Value));
    }

    private static TelegramSignalMonitor Monitor(PaperFixture fixture, List<Candle> candles, IndicatorFeed indicators, RecordingSender sender) =>
        new(fixture.Db, new FakeMarket(candles), indicators, sender, Config(), fixture.Clock, Options.Create(new BinanceOptions()));
    private static IOptions<TelegramOptions> Config() => Options.Create(new TelegramOptions { Enabled = true, BotToken = "123456:test-token", ChatId = "12345" });
    private static StrategySignal Signal() => new() { Symbol = "BTCUSDT", Interval = "15m", StrategyName = "ema-cross", Action = SignalAction.Buy, Price = 100.25m, Reason = "EMA cross confirmed." };
    private static List<Candle> MakeCandles(DateTimeOffset now) => Enumerable.Range(0, 230).Select(i => new Candle
    {
        Symbol = "BTCUSDT", Interval = "15m", OpenTime = now.AddMinutes((i - 230) * 15), CloseTime = now.AddMinutes((i - 229) * 15).AddMilliseconds(-1),
        Open = 100, High = 102, Low = 99, Close = 101, Volume = 1000
    }).ToList();
    private static Candle Next(Candle previous) => new() { Symbol = "BTCUSDT", Interval = "15m", OpenTime = previous.OpenTime.AddMinutes(15), CloseTime = previous.CloseTime.AddMinutes(15), Open = 100, High = 102, Low = 99, Close = 101, Volume = 1000 };
    private static void AddClosed(PaperFixture fixture, List<Candle> candles) { candles.Add(Next(candles[^1])); fixture.Clock.Now = fixture.Clock.Now.AddMinutes(15); }
    private sealed class IndicatorFeed : IIndicatorService
    {
        private readonly Dictionary<DateTimeOffset, IndicatorSnapshot> values = [];
        public void Set(Candle candle, decimal ema9, decimal rsi = 50, decimal ema50 = 100) => values[candle.OpenTime] = new IndicatorSnapshot
            { Timestamp = candle.OpenTime, Ema9 = ema9, Ema21 = 100, Rsi14 = rsi, MacdHistogram = 0, Ema50 = ema50 };
        public IReadOnlyList<IndicatorSnapshot> Calculate(string symbol, string interval, IReadOnlyList<Candle> candles) => candles
            .Select(c => values.GetValueOrDefault(c.OpenTime) ?? new IndicatorSnapshot { Timestamp = c.OpenTime, Ema9 = 100, Ema21 = 100, Rsi14 = 50, MacdHistogram = 0 }).ToArray();
    }
    private sealed class RecordingSender : ITelegramNotifier
    {
        public List<StrategySignal> Signals { get; } = [];
        public bool Fail { get; set; }
        public Task SendSignalAsync(StrategySignal signal, DateTimeOffset candleClosedAt, CancellationToken ct)
        {
            if (Fail) throw new TelegramDeliveryException("Delivery failed.");
            Signals.Add(signal); return Task.CompletedTask;
        }
    }
    private static HttpResponseMessage Json(HttpStatusCode code, string body) => new(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => send(request);
    }
}
