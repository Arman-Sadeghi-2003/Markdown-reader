using System.IO;
using Microsoft.Data.Sqlite;

namespace MarkdownReader.Translation;

internal sealed class MyMemoryBudget(string directory, TimeProvider clock)
{
    internal static MyMemoryBudget ForUser() => new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MarkdownReader", "MyMemory"), TimeProvider.System);

    internal int Used(CancellationToken token) => Reserve(0, int.MaxValue, token);

    // Independent of cache state. An immediate SQLite transaction serializes competing writers.
    internal int Reserve(int units, int limit, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            Directory.CreateDirectory(directory);
            PersistentCache.InitializeSqlite();
            using var db = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = Path.Combine(directory, "usage.sqlite"), Pooling = false, DefaultTimeout = 1
            }.ToString());
            db.Open();
            using var tx = db.BeginTransaction(deferred: false);
            using var cmd = db.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                CREATE TABLE IF NOT EXISTS attempts(time INTEGER NOT NULL, units INTEGER NOT NULL CHECK(units > 0));
                DELETE FROM attempts WHERE time <= $cutoff;
                """;
            var now = clock.GetUtcNow();
            cmd.Parameters.AddWithValue("$cutoff", now.AddHours(-24).UtcTicks);
            cmd.ExecuteNonQuery();
            cmd.CommandText = "SELECT COALESCE(SUM(units),0) FROM attempts";
            long used = (long)cmd.ExecuteScalar()!;
            if (used > limit - units) throw new MyMemoryException(MyMemoryFailure.LocalBudget);
            if (units == 0) return checked((int)used);
            cmd.CommandText = "INSERT INTO attempts VALUES($now,$units)";
            cmd.Parameters.AddWithValue("$now", now.UtcTicks);
            cmd.Parameters.AddWithValue("$units", units);
            cmd.ExecuteNonQuery();
            token.ThrowIfCancellationRequested();
            tx.Commit();
            return (int)used + units;
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
        {
            throw new MyMemoryException(MyMemoryFailure.BudgetUnavailable);
        }
    }
}
