using TradingBot.Infrastructure;

var source = Environment.GetEnvironmentVariable("MIGRATION_SQLITE_PATH");
var target = Environment.GetEnvironmentVariable("MIGRATION_POSTGRES_CONNECTION");
if (string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(target))
{
    Console.Error.WriteLine("Set MIGRATION_SQLITE_PATH and MIGRATION_POSTGRES_CONNECTION. Stop both applications and back up both databases first.");
    return 1;
}
try
{
    var count = await SqliteToPostgresMigration.ImportAsync(source, target);
    Console.WriteLine($"Imported and verified {count} rows. Keep the SQLite backup until cloud verification is complete.");
    return 0;
}
catch
{
    // Provider exceptions may contain connection details or row data.
    Console.Error.WriteLine("Import failed. Verify connectivity, an empty destination, and a current SQLite schema. The destination data transaction was rolled back; the source was not modified.");
    return 1;
}
