using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TradingBot.Api;
using TradingBot.Application;
using TradingBot.Application.Indicators;
using TradingBot.Infrastructure;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(server => server.Limits.MaxRequestBodySize = 64 * 1024);
builder.Services.Configure<BinanceOptions>(options =>
{
    options.ApiKey = Environment.GetEnvironmentVariable("BINANCE_API_KEY") ?? builder.Configuration["Binance:ApiKey"] ?? "";
    options.ApiSecret = Environment.GetEnvironmentVariable("BINANCE_API_SECRET") ?? builder.Configuration["Binance:ApiSecret"] ?? "";
    options.UseTestnet = bool.TryParse(Environment.GetEnvironmentVariable("BINANCE_USE_TESTNET"), out var testnet) ? testnet : builder.Configuration.GetValue("Binance:UseTestnet", true);
    options.MarketDataUseTestnet = bool.TryParse(Environment.GetEnvironmentVariable("BINANCE_MARKET_DATA_USE_TESTNET"), out var marketTestnet) ? marketTestnet : builder.Configuration.GetValue("Binance:MarketDataUseTestnet", false);
    // This app implements paper execution only; never advertise an executable real-trading mode.
    options.EnableRealTrading = false;
});
builder.Services.AddOptions<RiskOptions>().BindConfiguration("Risk").Validate(value =>
{
    try { Validation.Risk(value); return true; } catch (ArgumentException) { return false; }
}, "Invalid risk configuration.").ValidateOnStart();
builder.Services.AddOptions<PaperTradingOptions>().BindConfiguration("PaperTrading")
    .Validate(o => o.InitialBalance > 0 && o.FeePercent is >= 0 and <= 10 && o.SlippagePercent is >= 0 and < 100,
        "Invalid paper balance, fees, or slippage.").ValidateOnStart();
builder.Services.AddDbContext<TradingBotDbContext>(options => options.UseSqlite(
    builder.Configuration.GetConnectionString("Default") ?? "Data Source=tradingbot.db;Default Timeout=30"));
builder.Services.AddOptions<TelegramOptions>().BindConfiguration("Telegram")
    .Validate(TelegramOptions.IsValid, "Telegram alerts need a bot token and chat ID when enabled and a poll interval of 10–300 seconds.").ValidateOnStart();
builder.Services.AddHttpClient<ITelegramNotifier, TelegramNotifier>(http => http.Timeout = TimeSpan.FromSeconds(10))
    .RemoveAllLoggers();
builder.Services.AddScoped<TelegramSignalMonitor>();
builder.Services.AddHostedService<TelegramSignalBackgroundService>();
builder.Services.AddMemoryCache();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHttpClient<IBinanceMarketDataClient, BinanceMarketDataClient>(http => http.Timeout = TimeSpan.FromSeconds(10));
builder.Services.AddScoped<IIndicatorService, IndicatorService>();
builder.Services.AddScoped<IRiskSettingsService, RiskSettingsService>();
builder.Services.AddScoped<IPaperTradingService, PaperTradingService>();
builder.Services.AddScoped<IBacktestService, BacktestService>();
builder.Services.AddScoped<StrategyEngine>();
builder.Services.AddScoped<ITradingStrategy, TrendFollowingStrategy>();
builder.Services.AddScoped<ITradingStrategy, MeanReversionStrategy>();
builder.Services.AddScoped<ITradingStrategy, BreakoutStrategy>();
builder.Services.AddHostedService<MarketDataBackgroundService>();
builder.Services.AddSignalR().AddJsonProtocol(options => options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false)));
var origins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? ["http://localhost:5173", "http://127.0.0.1:5173"];
builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));
builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false)));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddProblemDetails();

var app = builder.Build();
app.UseOwnerAccess();
app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
{
    var exception = context.Features.Get<IExceptionHandlerFeature>()?.Error;
    var (status, message) = exception switch
    {
        BadHttpRequestException bad => (bad.StatusCode, "Invalid request. Check the request body and parameters."),
        ArgumentException argument => (400, argument.Message),
        TradingConflictException conflict => (409, conflict.Message),
        MarketDataException market => (502, market.Message),
        HttpRequestException => (502, "Unable to reach the market-data provider. Try again later."),
        OperationCanceledException => (504, "The request timed out. Try again later."),
        _ => (500, "Unexpected server error. Check the server logs using the trace ID.")
    };
    await Results.Problem(statusCode: status, title: message, extensions: new Dictionary<string, object?>
    {
        ["error"] = message, ["traceId"] = context.TraceIdentifier
    }).ExecuteAsync(context);
}));
app.UseCors();
// Local development app: block browser mutations from untrusted origins as well as disallowing CORS reads.
app.Use(async (context, next) =>
{
    var origin = context.Request.Headers.Origin.ToString();
    if (!HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method) &&
        !HttpMethods.IsOptions(context.Request.Method) && origin.Length > 0 && !origins.Contains(origin, StringComparer.OrdinalIgnoreCase))
    {
        context.Response.StatusCode = 403;
        await context.Response.WriteAsJsonAsync(new { error = "This origin is not allowed to change application state." });
        return;
    }
    await next();
});
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
app.MapTradingEndpoints();
app.MapHub<MarketHub>("/hubs/market");
if (Directory.Exists(Path.Combine(app.Environment.ContentRootPath, "wwwroot")))
{
    app.UseDefaultFiles();
    app.UseStaticFiles();
    app.MapFallback("/api/{**path}", () => Results.NotFound());
    app.MapFallback("/hubs/{**path}", () => Results.NotFound());
    app.MapFallbackToFile("index.html");
}
using (var scope = app.Services.CreateScope())
    await DatabaseInitializer.InitializeAsync(scope.ServiceProvider.GetRequiredService<TradingBotDbContext>(),
        scope.ServiceProvider.GetRequiredService<IOptions<PaperTradingOptions>>());
app.Run();

public partial class Program;
