using System.Net.Http.Json;
using Microsoft.Extensions.Caching.Memory;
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

public sealed class BinanceMarketDataClient(HttpClient http, IOptions<BinanceOptions> options, ILogger<BinanceMarketDataClient> logger, IMemoryCache cache) : IBinanceMarketDataClient
{
    private static readonly HashSet<string> PreferredUsdtBaseAssets =
    [
        "BTC", "ETH", "BNB", "SOL", "XRP", "DOGE", "ADA", "TRX", "LINK", "AVAX",
        "SUI", "LTC", "BCH", "DOT", "UNI", "HBAR", "XLM", "NEAR", "AAVE", "ETC",
        "ICP", "FIL", "ATOM", "OP", "ARB", "INJ", "ALGO", "VET", "RENDER", "FET",
        "WLD", "SEI", "TIA", "JUP", "PENDLE", "ENA", "CRV", "SAND", "MANA", "APT",
        "RUNE", "GRT", "EGLD", "IMX", "LDO", "MKR", "COMP", "SNX", "THETA", "GALA",
        "AXS", "DYDX", "STX", "AR", "KAS", "BONK", "PEPE", "SHIB", "FLOKI", "WIF"
    ];
    private static readonly SemaphoreSlim SymbolCacheLock = new(1, 1);
    private readonly BinanceOptions _options = options.Value;

    public async Task<IReadOnlyList<string>> GetSymbolsAsync(CancellationToken cancellationToken)
    {
        var key = _options.MarketDataRestBaseUrl + ":symbols";
        if (cache.TryGetValue<IReadOnlyList<string>>(key, out var cached)) return cached!;

        await SymbolCacheLock.WaitAsync(cancellationToken);
        try
        {
            if (cache.TryGetValue<IReadOnlyList<string>>(key, out cached)) return cached!;

            using var exchangeInfo = await GetJsonWithRetryAsync("/api/v3/exchangeInfo", cancellationToken);
            var allowedSymbols = exchangeInfo.RootElement.GetProperty("symbols").EnumerateArray()
                .Where(x => x.GetProperty("status").GetString() == "TRADING" && x.GetProperty("isSpotTradingAllowed").GetBoolean())
                .Select(x => x.GetProperty("symbol").GetString()!)
                .Where(x => x.EndsWith("USDT", StringComparison.OrdinalIgnoreCase) && PreferredUsdtBaseAssets.Contains(x[..^4]))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            using var tickers = await GetJsonWithRetryAsync("/api/v3/ticker/24hr", cancellationToken);
            var symbols = tickers.RootElement.EnumerateArray()
                .Select(x => new
                {
                    Symbol = x.GetProperty("symbol").GetString()!,
                    QuoteVolume = ParseDecimal(x.GetProperty("quoteVolume").GetString()!)
                })
                .Where(x => allowedSymbols.Contains(x.Symbol))
                .OrderByDescending(x => x.QuoteVolume)
                .Take(40)
                .Select(x => x.Symbol)
                .ToList();
            cache.Set(key, (IReadOnlyList<string>)symbols, TimeSpan.FromHours(1));
            return symbols;
        }
        finally
        {
            SymbolCacheLock.Release();
        }
    }

    public async Task<IReadOnlyList<Candle>> GetCandlesAsync(string symbol, string interval, int limit, CancellationToken cancellationToken)
    {
        Validation.Market(symbol, interval, limit);
        symbol = Validation.Symbol(symbol);
        var key = $"{_options.MarketDataRestBaseUrl}:{symbol}:{interval}:{limit}";
        if (cache.TryGetValue<IReadOnlyList<Candle>>(key, out var cached)) return cached!;
        var result = await FetchCandlesAsync(symbol, interval, limit, null, null, cancellationToken);
        cache.Set(key, result, TimeSpan.FromSeconds(3));
        return result;
    }

    private async Task<IReadOnlyList<Candle>> FetchCandlesAsync(string symbol, string interval, int limit, DateTimeOffset? start, DateTimeOffset? end, CancellationToken cancellationToken)
    {
        var path = $"/api/v3/klines?symbol={symbol}&interval={interval}&limit={limit}";
        if (start.HasValue) path += $"&startTime={start.Value.ToUnixTimeMilliseconds()}";
        if (end.HasValue) path += $"&endTime={end.Value.ToUnixTimeMilliseconds()}";
        using var json = await GetJsonWithRetryAsync(path, cancellationToken);
        return json.RootElement.EnumerateArray().Select(x => new Candle
        {
            Symbol = symbol.ToUpperInvariant(),
            Interval = interval,
            OpenTime = FromUnixMs(x[0].GetInt64()),
            Open = ParseDecimal(x[1].GetString()!),
            High = ParseDecimal(x[2].GetString()!),
            Low = ParseDecimal(x[3].GetString()!),
            Close = ParseDecimal(x[4].GetString()!),
            Volume = ParseDecimal(x[5].GetString()!),
            CloseTime = FromUnixMs(x[6].GetInt64()),
            QuoteVolume = ParseDecimal(x[7].GetString()!),
            NumberOfTrades = x[8].GetInt32()
        }).ToList();
    }

    public async Task<TickerDto> GetTickerAsync(string symbol, CancellationToken cancellationToken)
    {
        symbol = Validation.Symbol(symbol);
        var key = $"{_options.MarketDataRestBaseUrl}:{symbol}:ticker";
        if (cache.TryGetValue<TickerDto>(key, out var cached)) return cached!;
        using var json = await GetJsonWithRetryAsync($"/api/v3/ticker/24hr?symbol={symbol.ToUpperInvariant()}", cancellationToken);
        var root = json.RootElement;
        var result = new TickerDto(symbol, ParseDecimal(root.GetProperty("lastPrice").GetString()!), ParseDecimal(root.GetProperty("priceChangePercent").GetString()!), ParseDecimal(root.GetProperty("volume").GetString()!));
        cache.Set(key, result, TimeSpan.FromSeconds(3));
        return result;
    }

    public async Task<IReadOnlyList<Candle>> GetHistoricalCandlesAsync(string symbol, string interval, DateTimeOffset? start, DateTimeOffset? end, CancellationToken ct)
    {
        Validation.Market(symbol, interval, 1000);
        symbol = Validation.Symbol(symbol);
        var duration = interval switch { "5m" => TimeSpan.FromMinutes(5), "15m" => TimeSpan.FromMinutes(15),
            "1h" => TimeSpan.FromHours(1), "4h" => TimeSpan.FromHours(4), _ => TimeSpan.FromDays(1) };
        end ??= DateTimeOffset.UtcNow;
        if (!start.HasValue) return await FetchCandlesAsync(symbol, interval, 1000, null, end, ct);
        if ((end.Value - start.Value) / duration > 10_000)
            throw new ArgumentException("Backtests support up to 10,000 trading candles per request. Narrow the date range.");
        var cursor = start.Value - duration * 220;
        var result = new List<Candle>();
        while (cursor < end)
        {
            var batch = await FetchCandlesAsync(symbol, interval, 1000, cursor, end, ct);
            if (batch.Count == 0) break;
            result.AddRange(batch);
            var next = batch[^1].CloseTime.AddMilliseconds(1);
            if (next <= cursor) throw new MarketDataException("Market data did not advance during pagination.");
            cursor = next;
            if (batch.Count < 1000) break;
        }
        return result;
    }

    private async Task<JsonDocument> GetJsonWithRetryAsync(string path, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            using var response = await http.GetAsync(_options.MarketDataRestBaseUrl + path, cancellationToken);
            var status = (int)response.StatusCode;
            if ((status == 429 || status >= 500) && attempt < 4)
            {
                var delay = response.Headers.RetryAfter?.Delta
                    ?? (response.Headers.RetryAfter?.Date - DateTimeOffset.UtcNow)
                    ?? TimeSpan.FromSeconds(attempt * 2);
                await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(delay.TotalSeconds, 1, 30)), cancellationToken);
                continue;
            }
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Binance API returned HTTP {Status} for {Path}", status, path);
                if (status == 400) throw new ArgumentException("Binance rejected the market request. Check the symbol and date range.");
                throw new MarketDataException($"Market data is unavailable (upstream HTTP {status}). Try again later.");
            }
            return await response.Content.ReadFromJsonAsync<JsonDocument>(cancellationToken)
                ?? throw new MarketDataException("Market data returned an empty response.");
        }
    }

    private static decimal ParseDecimal(string value) => decimal.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture);

    private static DateTimeOffset FromUnixMs(long value) => DateTimeOffset.FromUnixTimeMilliseconds(value);
}

