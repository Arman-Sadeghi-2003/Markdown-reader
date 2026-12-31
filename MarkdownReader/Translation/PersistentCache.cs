using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace MarkdownReader.Translation;

internal sealed class PersistentCache(string directory, TimeProvider clock, long maxBytes = 100L * 1024 * 1024)
{
    internal static PersistentCache ForUser() => new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MarkdownReader", "TranslationCache"),
        TimeProvider.System);

    private static readonly Lazy<bool> Native = new(() =>
    {
        SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_winsqlite3());
        return true;
    });
    internal static void InitializeSqlite() => _ = Native.Value;
    private string Marker => Path.Combine(directory, "enabled");
    private string Database => Path.Combine(directory, "segments.sqlite");

    private T Locked<T>(Func<T> action)
    {
        using var mutex = new Mutex(false, "MarkdownReader.TranslationCache.v1",
            new NamedWaitHandleOptions { CurrentUserOnly = true, CurrentSessionOnly = false });
        try { mutex.WaitOne(); } catch (AbandonedMutexException) { }
        try { return action(); } finally { mutex.ReleaseMutex(); }
    }

    private string? Generation() => File.Exists(Marker) ? File.ReadAllText(Marker) : null;
    internal bool Enabled => File.Exists(Marker);

    internal void SetEnabled(bool enable) => Locked(() =>
    {
        if (enable && !Enabled) Renew();
        if (!enable && Enabled) File.Delete(Marker);
        return true;
    });

    private void Renew() => AzureFiles.Write(Marker, Encoding.ASCII.GetBytes(Guid.NewGuid().ToString("N")));

    internal void Clear() => Locked(() =>
    {
        if (Enabled) Renew(); // Invalidate writes from translations started before Clear.
        RemoveDatabase();
        return true;
    });

    private void RemoveDatabase()
    {
        if (!Directory.Exists(directory)) return;
        foreach (var suffix in new[] { "", "-journal", "-wal", "-shm" }) File.Delete(Database + suffix);
    }

    private static byte[] KeyBytes(SegmentKey key) => SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(key));
    private long Now => clock.GetUtcNow().UtcTicks;

    private void Transaction(Action<SqliteCommand> work)
    {
        _ = Native.Value;
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Database, Pooling = false }.ToString());
        db.Open();
        using var transaction = db.BeginTransaction();
        using var cmd = db.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandText = "PRAGMA user_version";
        var version = (long)cmd.ExecuteScalar()!;
        if (version > 1) return; // A newer reader owns this schema.
        if (version == 0)
        {
            cmd.CommandText = "PRAGMA user_version=1";
            cmd.ExecuteNonQuery();
        }
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS Segments(
                id BLOB PRIMARY KEY, payload BLOB NOT NULL, created INTEGER NOT NULL,
                expires INTEGER NOT NULL, accessed INTEGER NOT NULL) WITHOUT ROWID;
            DELETE FROM Segments WHERE expires <= $now;
            """;
        cmd.Parameters.AddWithValue("$now", Now);
        cmd.ExecuteNonQuery();
        work(cmd);
        transaction.Commit();
    }

    private static bool Corrupt(SqliteException ex) => ex.SqliteErrorCode is 11 or 26;

    internal (string? Generation, Dictionary<int,string> Hits) Read(SegmentKey[] keys) => Locked(() =>
    {
        var generation = Generation();
        var hits = new Dictionary<int,string>();
        if (generation == null || !File.Exists(Database)) return (generation, hits);
        try
        {
            Transaction(cmd =>
            {
                var id = cmd.Parameters.Add("$id", SqliteType.Blob);
                for (int i = 0; i < keys.Length; i++)
                {
                    var digest = KeyBytes(keys[i]);
                    id.Value = digest;
                    cmd.CommandText = "SELECT payload FROM Segments WHERE id=$id AND length(payload) <= 8388608";
                    if (cmd.ExecuteScalar() is not byte[] payload) continue;
                    try
                    {
                        var bytes = ProtectedData.Unprotect(payload, digest, DataProtectionScope.CurrentUser);
                        try { hits[i] = Encoding.UTF8.GetString(bytes); }
                        finally { CryptographicOperations.ZeroMemory(bytes); }
                        cmd.CommandText = "UPDATE Segments SET accessed=$now WHERE id=$id";
                    }
                    catch (CryptographicException)
                    {
                        cmd.CommandText = "DELETE FROM Segments WHERE id=$id";
                    }
                    cmd.ExecuteNonQuery();
                }
            });
        }
        catch (SqliteException ex) when (Corrupt(ex)) { RemoveDatabase(); hits.Clear(); }
        return (generation, hits);
    });

    internal void Store(string generation, SegmentKey[] keys, IEnumerable<Segment> values) => Locked(() =>
    {
        if (Generation() != generation) return false;
        void Write(SqliteCommand cmd)
        {
            var id = cmd.Parameters.Add("$id", SqliteType.Blob);
            var blob = cmd.Parameters.Add("$payload", SqliteType.Blob);
            cmd.Parameters.AddWithValue("$expiry", Now + TimeSpan.FromDays(30).Ticks);
            cmd.CommandText = "INSERT OR REPLACE INTO Segments VALUES ($id,$payload,$now,$expiry,$now)";
            foreach (var value in values)
            {
                var digest = KeyBytes(keys[value.Id]);
                id.Value = digest;
                var bytes = Encoding.UTF8.GetBytes(value.Text);
                try { blob.Value = ProtectedData.Protect(bytes, digest, DataProtectionScope.CurrentUser); }
                finally { CryptographicOperations.ZeroMemory(bytes); }
                cmd.ExecuteNonQuery();
            }
            cmd.CommandText = """
                DELETE FROM Segments WHERE id IN (
                    SELECT id FROM (
                        SELECT id, SUM(length(payload)) OVER (ORDER BY accessed DESC, created DESC, id) AS total
                        FROM Segments
                    ) WHERE total > $limit
                )
                """;
            cmd.Parameters.AddWithValue("$limit", maxBytes);
            cmd.ExecuteNonQuery();
        }
        try { Transaction(Write); }
        catch (SqliteException ex) when (Corrupt(ex)) { RemoveDatabase(); Transaction(Write); }
        return true;
    });
}
