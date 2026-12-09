using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace TradingBot.Infrastructure;

public static class DatabaseTransactions
{
    // The same transaction-scoped lock covers account creation, orders, resets,
    // valuation, and settings writes. PostgreSQL row locks cannot lock a missing account.
    public static async Task<IDbContextTransaction> BeginWriteAsync(TradingBotDbContext db, CancellationToken ct)
    {
        var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            if (db.Database.IsNpgsql())
                await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(74839102)", ct);
            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }
}
