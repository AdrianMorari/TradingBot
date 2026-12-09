using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TradingBot.Domain;

namespace TradingBot.Infrastructure;

public static class SqliteToPostgresMigration
{
    // Run offline with both applications stopped. The source is opened read-only;
    // a single destination transaction prevents partial imports on failure.
    public static async Task<long> ImportAsync(string sourcePath, string destinationConnection, CancellationToken ct = default)
    {
        if (!File.Exists(sourcePath)) throw new ArgumentException("The source SQLite file does not exist.");
        var sqlite = new SqliteConnectionStringBuilder { DataSource = Path.GetFullPath(sourcePath), Mode = SqliteOpenMode.ReadOnly };
        await using var source = new TradingBotDbContext(new DbContextOptionsBuilder<TradingBotDbContext>().UseSqlite(sqlite.ToString()).Options);
        await using var target = new TradingBotDbContext(new DbContextOptionsBuilder<TradingBotDbContext>().UseNpgsql(destinationConnection).Options);
        await target.Database.EnsureCreatedAsync(ct);
        await using var transaction = await target.Database.BeginTransactionAsync(ct);
        // Prevent two import tools from racing. All application instances must also be stopped.
        await target.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(74839102)", ct);
        var counts = new List<long>();
        counts.Add(await CopyAsync<Candle>(source, target, ct));
        counts.Add(await CopyAsync<IndicatorSnapshot>(source, target, ct));
        counts.Add(await CopyAsync<StrategySignal>(source, target, ct));
        counts.Add(await CopyAsync<PaperAccount>(source, target, ct));
        counts.Add(await CopyAsync<PaperPosition>(source, target, ct));
        counts.Add(await CopyAsync<PaperTrade>(source, target, ct));
        counts.Add(await CopyAsync<BacktestRun>(source, target, ct));
        counts.Add(await CopyAsync<BacktestTrade>(source, target, ct));
        counts.Add(await CopyAsync<AppSetting>(source, target, ct));
        counts.Add(await CopyAsync<AuditLog>(source, target, ct));
        await transaction.CommitAsync(ct);
        return counts.Sum();
    }

    private static async Task<long> CopyAsync<T>(TradingBotDbContext source, TradingBotDbContext target, CancellationToken ct) where T : class
    {
        if (await target.Set<T>().AnyAsync(ct))
            throw new InvalidOperationException("Destination must be empty. Existing data will never be overwritten.");
        var dates = typeof(T).GetProperties().Where(p => p.PropertyType == typeof(DateTimeOffset)).ToArray();
        long count = 0;
        var batch = new List<T>(500);
        await foreach (var row in source.Set<T>().AsNoTracking().AsAsyncEnumerable().WithCancellation(ct))
        {
            foreach (var date in dates) date.SetValue(row, ((DateTimeOffset)date.GetValue(row)!).ToUniversalTime());
            batch.Add(row);
            if (batch.Count == 500) await FlushAsync();
        }
        if (batch.Count > 0) await FlushAsync();
        if (await target.Set<T>().LongCountAsync(ct) != count) throw new InvalidOperationException("Imported row count did not match.");

        var entity = target.Model.FindEntityType(typeof(T))!;
        if (entity.FindPrimaryKey()!.Properties.Single().Name == "Id")
        {
            // Identifiers come only from our EF model, never user input. Explicit imported
            // IDs do not advance PostgreSQL identity sequences automatically.
            using var quoting = new NpgsqlCommandBuilder();
            var table = quoting.QuoteIdentifier(entity.GetTableName()!);
            var sql = $"SELECT setval(pg_get_serial_sequence('{table}', 'Id'), COALESCE(MAX(\"Id\"), 1), MAX(\"Id\") IS NOT NULL) FROM {table}";
            await target.Database.ExecuteSqlRawAsync(sql, ct);
        }
        return count;

        async Task FlushAsync()
        {
            target.Set<T>().AddRange(batch);
            await target.SaveChangesAsync(ct);
            count += batch.Count;
            target.ChangeTracker.Clear();
            batch.Clear();
        }
    }
}
