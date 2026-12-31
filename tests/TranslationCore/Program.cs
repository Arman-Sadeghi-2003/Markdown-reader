using MarkdownReader.Translation;

if (args.Contains("--ollama-local"))
{
    Console.WriteLine(await OllamaLocalChecks.RunAsync());
    return;
}
if (args.Contains("--ollama-cloud"))
{
    Console.WriteLine(await OllamaCloudChecks.RunAsync());
    return;
}
if (args.Contains("--translation-settings"))
{
    await TranslationSettingsChecks.RunAsync();
    Console.WriteLine("Translation settings and deferred Save As checks passed.");
    return;
}
if (args.Contains("--mymemory-cache"))
{
    await MyMemoryChecks.Cache();
    await PersistentChecks.RunAsync();
    return;
}
if (args.Contains("--mymemory-pipeline"))
{
    await MyMemoryChecks.Pipeline();
    return;
}
if (args.Contains("--mymemory"))
{
    await MyMemoryChecks.Run();
    return;
}
if (args.Contains("--google-viewer-fixture"))
{
    var google = await GoogleChecks.CheckDesktopWorkflow();
    Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new { original = google.Original.Source,
        markdown = google.Markdown, provider = google.ProviderId }));
    return;
}
var fixture = await StructuredChecks.RunAsync();
if (args.Contains("--viewer-fixture"))
{
    Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(fixture));
    return;
}
await MyMemoryChecks.Run();
await MyMemoryChecks.Pipeline();
await MyMemoryChecks.Cache();
await OllamaCloudChecks.RunAsync();
await OllamaLocalChecks.RunAsync();
await PreviewChecks.RunAsync();
await PersistentChecks.RunAsync();
await AzureChecks.RunAsync();
await GoogleChecks.RunAsync();
await AzurePolicyChecks.RunAsync();
var pair = new LanguagePair("en", "fa");
var scriptPair = new LanguagePair("en", "zh-Hant");
var qualified = new HashSet<LanguagePair> { pair, scriptPair, new("fa", "en") };
Segment[] input = [new(4, "Hello"), new(9, "World")];
var fake = new FakeProvider();
Task<IReadOnlyList<Segment>> Run(LanguagePair direction, CancellationToken token = default) =>
    TranslationBatchRunner.RunAsync(fake, direction, qualified, input, token);

static async Task Reject<T>(Func<Task> run) where T : Exception
{
    try { await run(); }
    catch (T) { return; }
    throw new Exception($"Expected {typeof(T).Name}");
}

await Run(new("en", "en"));
if (fake.Discoveries != 0) throw new Exception("Same-language discovery");
var translated = await Run(pair);
if (!translated.SequenceEqual(new Segment[] { new(4, "سلام"), new(9, "جهان") }))
    throw new Exception("Translation order or content");
await Reject<NotSupportedException>(() => Run(new("fa", "en")));
await Reject<NotSupportedException>(() => Run(new("auto", "fa")));
await Reject<NotSupportedException>(() => Run(new("en", "zh-Hans")));
qualified.Remove(scriptPair);
await Reject<NotSupportedException>(() => Run(scriptPair));
if (fake.Translations != 1) throw new Exception("Disallowed pair reached translation");
foreach (var failure in new[] { "missing", "duplicate", "foreign", "stale" })
{
    fake.Failure = failure;
    await Reject<InvalidDataException>(() => Run(pair));
}
using var cancel = new CancellationTokenSource();
fake.BeforeReply = cancel.Cancel;
fake.Failure = "";
await Reject<OperationCanceledException>(() => Run(pair, cancel.Token));
Console.WriteLine("Translation batch checks passed.");

var session = new TranslationSession();
var source = "---\r\ntitle: Demo\r\n---\r\n# Header\r\n\r\nHello\r\n\r\n`Keep`\r\n\r\nWorld\r\n\r\n```text\r\nHello\r\n```\r\n";
var first = new DocumentSnapshot("A", source);
session.SetDocument(first);
var provider = new SessionFake();
var completed = await session.TranslateAsync(provider, pair, qualified);
var expected = source.Replace("# Header", "# عنوان").Replace("\r\n\r\nHello\r\n", "\r\n\r\nسلام\r\n").Replace("World", "جهان");
if (completed.Markdown != expected || first.Source != source || session.Variant != completed)
    throw new Exception("Markdown reconstruction or original snapshot");
provider.Invalid = true;
await Reject<InvalidDataException>(() => session.TranslateAsync(provider, pair, qualified));
if (session.Variant != completed) throw new Exception("Failed job replaced validated variant");

provider = new SessionFake { Pause = true };
var pending = session.TranslateAsync(provider, pair, qualified);
await provider.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
session.SetDocument(new("B", "Hello"));
if (!provider.Token.IsCancellationRequested) throw new Exception("Old request still active");
var second = await session.TranslateAsync(new SessionFake(), pair, qualified);
provider.Release.SetResult();
await Reject<OperationCanceledException>(() => pending);
if (session.Variant != second || second.Markdown != "سلام") throw new Exception("Stale variant committed");
Console.WriteLine("Translation session checks passed.");

var clock = new TestClock();
var metadata = new FakeProvider();
var catalog = new TranslationCatalog(metadata, new("qa-1", "fake", "1",
    new HashSet<LanguagePair> { pair, new("EN", "zh-hant") }), TimeSpan.FromMinutes(1), clock);
var discovered = await catalog.DiscoverAsync(default);
if (!discovered.Pairs.SetEquals(new[] { pair, scriptPair })) throw new Exception("Canonical catalog");
await catalog.DiscoverAsync(default);
if (metadata.Discoveries != 1) throw new Exception("Metadata cache missed");
clock.Now += TimeSpan.FromMinutes(2);
await catalog.DiscoverAsync(default);
if (metadata.Discoveries != 2) throw new Exception("Expired metadata used");
metadata.Offline = true;
await Reject<IOException>(() => catalog.RefreshAsync(default));
await Reject<IOException>(() => catalog.DiscoverAsync(default));

var rich = new DocumentSnapshot("rich",
    "# Header\n\n# Header\n\n[Hello](#header-1)\n\n- [x] Hello\n\n| Header |\n| --- |\n| World |\n\n![Hello](local.png)\n\n`Hello` and 42 kg\n");
session.SetDocument(rich);
var rendered = await session.TranslateAsync(new SessionFake(), pair, qualified);
var golden = rich.Source.Replace("[Hello]", "[سلام]").Replace("[x] Hello", "[x] سلام")
    .Replace("| Header |", "| عنوان |").Replace("| World |", "| جهان |");
if (rendered.Markdown != golden || rendered.Coverage.Preserved.Count == 0)
    throw new Exception("Markdown structural fixture");
foreach (var mode in new[] { SourceMode.PlainText, SourceMode.Compatibility })
{
    session.SetDocument(new("mode", "Hello\r\n\r\nWorld", mode));
    var tested = await session.TranslateAsync(new SessionFake(), pair, qualified);
    var wanted = mode == SourceMode.PlainText ? "سلام\r\n\r\nجهان" : "Hello\r\n\r\nWorld";
    if (tested.Markdown != wanted) throw new Exception("Mode reconstruction");
}
foreach (var next in new DocumentSnapshot?[] { first, first with { Source = "World" }, null })
{
    session.SetDocument(first);
    var slow = new SessionFake { Pause = true };
    var work = session.TranslateAsync(slow, pair, qualified);
    await slow.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
    session.SetDocument(next);
    await Reject<OperationCanceledException>(() => work.WaitAsync(TimeSpan.FromSeconds(5)));
    slow.Release.SetResult();
    if (session.Variant != null) throw new Exception("Reload or close retained stale output");
}
Console.WriteLine("Catalog, structural coverage, reload and departure checks passed.");

var file = Path.GetTempFileName();
try
{
    await File.WriteAllTextAsync(file, source);
    var bytes = await File.ReadAllBytesAsync(file);
    var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
    session.SetDocument(new("file", await File.ReadAllTextAsync(file)));
    var good = await session.TranslateAsync(new SessionFake(), pair, qualified);
    if (good.SourceHash != hash || good.ProviderId != "session-fake") throw new Exception("Variant provenance");
    await Reject<InvalidDataException>(() => session.TranslateAsync(new SessionFake { Invalid = true }, pair, qualified));
    using var stopped = new CancellationTokenSource();
    stopped.Cancel();
    await Reject<OperationCanceledException>(() => session.TranslateAsync(new SessionFake(), pair, qualified, stopped.Token));
    var after = await File.ReadAllBytesAsync(file);
    if (!bytes.SequenceEqual(after)) throw new Exception("Original file changed");
}
finally { File.Delete(file); }
var cachedSession = new TranslationSession();
cachedSession.SetDocument(new("epoch-test", "Hello"));
var scoped = new CacheProbe();
async Task<int> Hits() => (await cachedSession.TranslateAsync(scoped, pair, qualified)).CacheHits;
if (await Hits() != 0 || await Hits() != 1) throw new Exception("Initial cache reuse");
scoped.CacheScope = scoped.CacheScope with { Revision = "2" };
if (await Hits() != 0) throw new Exception("Revision invalidation");
scoped.CacheScope = scoped.CacheScope with { Options = "new glossary" };
if (await Hits() != 0) throw new Exception("Options invalidation");
scoped.CacheScope = scoped.CacheScope with { Provider = "different" };
if (await Hits() != 0) throw new Exception("Provider invalidation");
cachedSession.SetDocument(new("mode", "Hello", SourceMode.PlainText));
if (await Hits() != 0) throw new Exception("Parser mode invalidation");
var separate = new TranslationSession();
separate.SetDocument(new("mode", "Hello", SourceMode.PlainText));
if ((await separate.TranslateAsync(scoped, pair, qualified)).CacheHits != 0)
    throw new Exception("Separate window shared cache");
Console.WriteLine("Session cache identity and isolation checks passed.");

internal sealed class CacheProbe : ITranslationProvider, ISessionCacheProvider
{
    public CacheScope CacheScope { get; set; } = new("probe", "1", "fixture");
    public Task<ProviderCapabilities> DiscoverAsync(CancellationToken token) =>
        Task.FromResult(new ProviderCapabilities(CacheScope.Provider, CacheScope.Revision,
            new HashSet<LanguagePair> { new("en", "fa") }, false));
    public Task<BatchReply> TranslateAsync(TranslationBatch batch, CancellationToken token) =>
        Task.FromResult(new BatchReply(batch.OperationId, batch.Segments));
}

internal sealed class TestClock : TimeProvider
{
    internal DateTimeOffset Now = DateTimeOffset.UnixEpoch;
    public override DateTimeOffset GetUtcNow() => Now;
}

internal sealed class FakeProvider : ITranslationProvider
{
    internal int Discoveries, Translations;
    internal bool Offline;
    internal string Failure = "";
    internal Action? BeforeReply;
    public Task<ProviderCapabilities> DiscoverAsync(CancellationToken cancellation)
    {
        Discoveries++;
        if (Offline) throw new IOException();
        return Task.FromResult(new ProviderCapabilities("fake", "1",
            new HashSet<LanguagePair> { new("en", "fa"), new("en", "zh-Hant") }, false));
    }
    public Task<BatchReply> TranslateAsync(TranslationBatch batch, CancellationToken cancellation)
    {
        Translations++;
        Segment[] result = [new(9, "جهان"), new(4, "سلام")];
        if (Failure == "missing") result = [result[0]];
        if (Failure == "duplicate") result[1] = result[0];
        if (Failure == "foreign") result[1] = new(99, "سلام");
        BeforeReply?.Invoke();
        return Task.FromResult(new BatchReply(Failure == "stale" ? Guid.Empty : batch.OperationId, result));
    }
}

internal sealed class SessionFake : ITranslationProvider
{
    internal bool Pause, Invalid;
    internal CancellationToken Token;
    internal TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task<ProviderCapabilities> DiscoverAsync(CancellationToken cancellation) =>
        Task.FromResult(new ProviderCapabilities("session-fake", "1",
            new HashSet<LanguagePair> { new("en", "fa") }, false));

    public async Task<BatchReply> TranslateAsync(TranslationBatch batch, CancellationToken cancellation)
    {
        Token = cancellation;
        Started.TrySetResult();
        if (Pause) await Release.Task; // Simulates a provider returning after cancellation.
        return new(batch.OperationId, batch.Segments.Reverse().Select(s => new Segment(s.Id,
            Invalid ? "# injected" : s.Text switch { "Hello" => "سلام", "World" => "جهان", "Header" => "عنوان",
                _ => throw new Exception("Unexpected text submitted") })).ToArray());
    }
}

