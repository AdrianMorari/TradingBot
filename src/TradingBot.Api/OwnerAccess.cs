using System.Security.Cryptography;
using System.Text;

namespace TradingBot.Api;

public static class OwnerAccess
{
    public static void UseOwnerAccess(this WebApplication app)
    {
        if (!app.Configuration.GetValue<bool>("Access:Enabled")) return;
        var username = app.Configuration["Access:Username"];
        var password = app.Configuration["Access:Password"];
        if (string.IsNullOrWhiteSpace(username) || username.Contains(':') ||
            string.IsNullOrWhiteSpace(password) || password.Length < 16 || password == "REPLACE_WITH_A_RANDOM_PASSWORD")
            throw new InvalidOperationException("Owner access requires a username and a unique password of at least 16 characters.");
        var expected = SHA256.HashData(Encoding.UTF8.GetBytes($"{username}:{password}"));
        app.Use(async (context, next) =>
        {
            // Only liveness is public; API, pages, assets and hub negotiation are protected.
            if (context.Request.Path == "/health" && HttpMethods.IsGet(context.Request.Method))
            {
                await next(context);
                return;
            }
            var header = context.Request.Headers.Authorization.ToString();
            var allowed = false;
            if (header.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    var supplied = SHA256.HashData(Convert.FromBase64String(header[6..].Trim()));
                    allowed = CryptographicOperations.FixedTimeEquals(expected, supplied);
                }
                catch (FormatException) { }
            }
            if (!allowed)
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.Headers.WWWAuthenticate = "Basic realm=\"TradingBot\", charset=\"UTF-8\"";
                context.Response.Headers.CacheControl = "no-store";
                return;
            }
            context.Response.Headers.CacheControl = "private, no-store";
            await next(context);
        });
    }
}
