using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace TradingBot.Infrastructure;

public static class DatabaseConfiguration
{
    public static void Configure(DbContextOptionsBuilder options, IConfiguration configuration)
    {
        var provider = configuration["Database:Provider"] ?? "Sqlite";
        var connection = configuration.GetConnectionString("Default");
        if (provider.Equals("Postgres", StringComparison.OrdinalIgnoreCase))
        {
            if (!string.IsNullOrWhiteSpace(configuration["Database:Host"]))
            {
                // Build structurally: generated database passwords can contain connection-string delimiters.
                connection = new NpgsqlConnectionStringBuilder
                {
                    Host = configuration["Database:Host"],
                    Port = configuration.GetValue("Database:Port", 5432),
                    Database = configuration["Database:Name"],
                    Username = configuration["Database:Username"],
                    Password = configuration["Database:Password"],
                    SslMode = configuration.GetValue("Database:SslMode", SslMode.Require)
                }.ToString();
            }
            if (string.IsNullOrWhiteSpace(connection))
                throw new InvalidOperationException("Postgres requires ConnectionStrings__Default.");
            options.UseNpgsql(connection);
        }
        else if (provider.Equals("Sqlite", StringComparison.OrdinalIgnoreCase))
            options.UseSqlite(connection ?? "Data Source=tradingbot.db;Default Timeout=30");
        else throw new InvalidOperationException("Database:Provider must be Sqlite or Postgres.");
    }
}
