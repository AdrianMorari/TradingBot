using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TradingBot.Application;
using TradingBot.Domain;

namespace TradingBot.Infrastructure;

public sealed class RiskSettingsService(TradingBotDbContext db, IOptions<RiskOptions> defaults) : IRiskSettingsService
{
    private const string SettingsKey = "risk";
    public async Task<RiskOptions> GetAsync(CancellationToken cancellationToken)
    {
        var saved = await db.AppSettings.AsNoTracking().SingleOrDefaultAsync(s => s.Key == SettingsKey, cancellationToken);
        var value = saved is null ? defaults.Value with { } : JsonSerializer.Deserialize<RiskOptions>(saved.Value)
            ?? throw new InvalidOperationException("Stored risk settings are invalid.");
        Validation.Risk(value);
        return value;
    }

    public async Task<RiskOptions> SaveAsync(RiskOptions settings, CancellationToken cancellationToken)
    {
        Validation.Risk(settings);
        await using var transaction = await DatabaseTransactions.BeginWriteAsync(db, cancellationToken);
        var row = await db.AppSettings.FindAsync([SettingsKey], cancellationToken);
        if (row is null) db.AppSettings.Add(new AppSetting { Key = SettingsKey, Value = JsonSerializer.Serialize(settings) });
        else row.Value = JsonSerializer.Serialize(settings);
        db.AuditLogs.Add(new AuditLog { Mode = TradeMode.Paper, Action = "Risk settings update", Details = JsonSerializer.Serialize(settings) });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return settings;
    }
}
