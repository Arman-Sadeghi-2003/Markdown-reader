using System.Net;
using System.Text;
using Microsoft.Data.Sqlite;
using MarkdownReader.Translation;

internal static class PersistentChecks
{
    internal static async Task RunAsync()
    {
        var temp = Directory.CreateTempSubdirectory("translation-sqlite-").FullName;
        try
        {
            var directory = Path.Combine(temp, "cache");
            var database = Path.Combine(directory, "segments.sqlite");
            var clock = new TestClock();
            int http = 0;
            var pair = new LanguagePair("en", "fa");
            var qualified = new HashSet<LanguagePair> { pair };
            var store = new PersistentCache(directory, clock);
            async Task<DocumentVariant> Run(bool reuse = true)
            {
                var session = new TranslationSession(new PersistentCache(directory, clock));
                session.SetDocument(new("test", "Unique sample"));
                using var transport = new AzureTranslator(() => "dummy", null, new MockHttp(() => http++));
                var workflow = new AzureWorkflow(transport, new AzureUsage(Path.Combine(temp, "usage")),
                    (_, _) => Task.FromResult(true), () => "dummy-account-epoch");
                return await session.TranslateAsync(workflow, pair, qualified, useCache: reuse);
            }
            static void Check(bool ok, string description)
            {
                if (!ok) throw new Exception(description);
            }
            await Run();
            Check(!Directory.Exists(directory), "Default mode created cache files");
            store.SetEnabled(true);
            Check((await Run()).CacheHits == 0, "First opt-in lookup");
            var before = http;
            Check((await Run()).CacheHits == 1 && http == before, "Fresh session made HTTP request");
            var disk = Encoding.UTF8.GetString(await File.ReadAllBytesAsync(database));
            Check(!disk.Contains("Unique sample") && !disk.Contains("unique result"), "Plaintext database content");
            clock.Now += TimeSpan.FromDays(30);
            Check((await Run()).CacheHits == 0 && http == before + 2, "Expiry deadline missed");
            store.Clear();
            Check(!File.Exists(database) && store.Enabled && (await Run()).CacheHits == 0, "Clear did not reset entries");

            using (var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = database, Pooling = false }.ToString()))
            {
                db.Open();
                using var command = db.CreateCommand();
                command.CommandText = "UPDATE Segments SET payload=zeroblob(32)";
                command.ExecuteNonQuery();
            }
            Check((await Run()).CacheHits == 0 && (await Run()).CacheHits == 1, "Damaged ciphertext did not recover");
            await File.WriteAllTextAsync(database, "synthetic corrupt database");
            before = http;
            Check((await Run(false)).CacheHits == 0 && http == before + 2 &&
                await File.ReadAllTextAsync(database) == "synthetic corrupt database", "Disabled reuse touched database");
            Check((await Run()).CacheHits == 0 && (await Run()).CacheHits == 1, "Database recovery failed");
            var key = new SegmentKey(new CacheScope("probe", "1", "fixture"), pair, SourceMode.Markdown, "text", "left", "right", "1");
            var epoch = store.Read([key]).Generation!;
            store.Clear();
            store.Store(epoch, [key], [new Segment(0, "delayed result")]);
            Check(!File.Exists(database), "In-flight job repopulated cleared cache");
            var small = new PersistentCache(directory, clock, maxBytes: 16);
            small.Store(small.Read([key]).Generation!, [key], [new Segment(0, "oversize")]);
            Check(small.Read([key]).Hits.Count == 0, "Payload cap exceeded");
            store.SetEnabled(false);
            Check((await Run()).CacheHits == 0, "Opt-out still read disk cache");
            store.Clear();
            Check(!File.Exists(database) && !store.Enabled, "Clear while opted out");
            Console.WriteLine("Mock HTTP persistent cache checks passed.");
        }
        finally { Directory.Delete(temp, true); }
    }

    private sealed class MockHttp(Action count) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            count();
            var json = request.Method == HttpMethod.Get ? """{"translation":{"en":{},"fa":{}}}"""
                : """[{"translations":[{"to":"fa","text":"unique result"}]}]""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) });
        }
    }
}
