using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;
using TradingBot.Infrastructure;

namespace TradingBot.Tests;

public sealed class DatabaseConfigurationTests
{
    [Fact]
    public void CloudBindingPreservesPasswordDelimiters()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:Provider"] = "Postgres", ["Database:Host"] = "db.example.com",
            ["Database:Name"] = "tradingbot", ["Database:Username"] = "owner",
            ["Database:Password"] = "test;password=with\"delimiters"
        }).Build();
        var options = new DbContextOptionsBuilder<TradingBotDbContext>();
        DatabaseConfiguration.Configure(options, config);
        using var db = new TradingBotDbContext(options.Options);
        var connection = new NpgsqlConnectionStringBuilder(db.Database.GetConnectionString());
        Assert.Equal(config["Database:Password"], connection.Password);
        Assert.Equal(SslMode.Require, connection.SslMode);
        Assert.True(db.Database.IsNpgsql());
    }

    [Fact]
    public void UnknownProviderFailsInsteadOfSilentlyUsingLocalStorage()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Database:Provider"] = "PostgreSqlTypo" }).Build();
        Assert.Throws<InvalidOperationException>(() => DatabaseConfiguration.Configure(new DbContextOptionsBuilder<TradingBotDbContext>(), config));
    }
}
