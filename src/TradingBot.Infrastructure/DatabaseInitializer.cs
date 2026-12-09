using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;
using TradingBot.Application;

namespace TradingBot.Infrastructure;

public static class DatabaseInitializer
{
    public static async Task InitializeAsync(TradingBotDbContext db, IOptions<PaperTradingOptions> options, CancellationToken ct = default)
    {
        await db.Database.EnsureCreatedAsync(ct);
        if (!db.Database.IsSqlite()) return;
        // Additive upgrade for starter databases created before migrations existed.
        // Preserve all accounts, positions, trades, and audit history.
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var connection = db.Database.GetDbConnection();
            await using var command = connection.CreateCommand();
            command.Transaction = transaction.GetDbTransaction();
            command.CommandText = "PRAGMA table_info('PaperPositions')";
            var hasFee = false;
            await using (var reader = await command.ExecuteReaderAsync(ct))
                while (await reader.ReadAsync(ct)) hasFee |= reader.GetString(1) == "EntryFeeRemaining";
            if (!hasFee)
            {
                await db.Database.ExecuteSqlRawAsync("ALTER TABLE PaperPositions ADD COLUMN EntryFeeRemaining TEXT NOT NULL DEFAULT '0.0'", ct);
                // Historical position fees were not stored; estimate them at the configured fee rate.
                foreach (var position in await db.PaperPositions.ToListAsync(ct))
                    position.EntryFeeRemaining = position.Quantity * position.EntryPrice * options.Value.FeePercent / 100m;
                await db.SaveChangesAsync(ct);
            }
            await transaction.CommitAsync(ct);
        }
        finally { await db.Database.CloseConnectionAsync(); }
    }
}
