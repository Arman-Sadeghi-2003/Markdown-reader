namespace MarkdownReader.Translation;

internal sealed record DocumentSnapshot(string Id, string Source, SourceMode Mode = SourceMode.Markdown);
internal sealed record DocumentVariant(DocumentSnapshot Original, LanguagePair Pair, string Markdown, TranslationPlan Coverage,
    Guid OperationId, string SourceHash, string? ProviderId, string? ProviderRevision, int CacheHits, int ChangedSegments);

internal sealed class TranslationSession(PersistentCache? persistence = null)
{
    private SegmentCache cache = new();
    private readonly object gate = new();
    private DocumentSnapshot? document;
    private CancellationTokenSource? active;
    private DocumentVariant? variant;

    internal bool PersistentEnabled => persistence?.Enabled == true;
    internal void SetPersistence(bool enabled)
    {
        lock (gate) { active?.CancelAsync(); persistence?.SetEnabled(enabled); cache = new(); }
    }
    internal void ClearCache()
    {
        lock (gate) { active?.CancelAsync(); persistence?.Clear(); cache = new(); }
    }

    private bool reuseEnabled = true;
    internal bool ReuseEnabled
    {
        get { lock (gate) return reuseEnabled; }
        set
        {
            lock (gate)
            {
                if (reuseEnabled == value) return;
                active?.CancelAsync();
                reuseEnabled = value;
            }
        }
    }

    internal DocumentSnapshot? CurrentDocument { get { lock (gate) return document; } }

    internal DocumentVariant? Variant { get { lock (gate) return variant; } }

    internal void SetDocument(DocumentSnapshot? next)
    {
        lock (gate)
        {
            active?.CancelAsync();
            active = null;
            document = next;
            variant = null;
        }
    }

    // Capture the same immutable snapshot for consent and for the eventual commit.
    internal async Task<DocumentVariant> TranslateMyMemoryAsync(DocumentSnapshot snapshot, LanguagePair pair,
        IReadOnlySet<LanguagePair> qualified, Func<DocumentSnapshot, MyMemoryDisclosure, CancellationToken, Task<bool>> consent,
        CancellationToken cancellation = default, string? email = null)
    {
        using var provider = new MyMemoryTranslator((disclosure, token) => consent(snapshot, disclosure, token), email);
        return await TranslateAsync(provider, pair, qualified, cancellation, expectedDocument: snapshot)
            .ConfigureAwait(false);
    }

    internal Task<DocumentVariant> TranslateAsync(ITranslationProvider provider, LanguagePair pair,
        IReadOnlySet<LanguagePair> qualified, CancellationToken cancellation = default, bool useCache = true,
        DocumentSnapshot? expectedDocument = null)
        => RunAsync(provider, null, pair, qualified, cancellation, useCache, expectedDocument);

    internal Task<DocumentVariant> TranslateAsync(AzureWorkflow cloud, LanguagePair pair,
        IReadOnlySet<LanguagePair> qualified, CancellationToken cancellation = default, bool useCache = true)
        => RunAsync(null, cloud, pair, qualified, cancellation, useCache);

    private async Task<DocumentVariant> RunAsync(ITranslationProvider? provider, AzureWorkflow? cloud,
        LanguagePair pair, IReadOnlySet<LanguagePair> qualified, CancellationToken cancellation, bool useCache,
        DocumentSnapshot? expectedDocument = null)
    {
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        operation.CancelAfter(TimeSpan.FromMinutes(10));
        DocumentSnapshot original;
        lock (gate)
        {
            if (expectedDocument != null && !ReferenceEquals(document, expectedDocument)) throw new OperationCanceledException();
            useCache &= reuseEnabled;
            original = document ?? throw new InvalidOperationException("No active document.");
            active?.CancelAsync();
            active = operation;
        }
        try
        {
            var operationId = Guid.NewGuid();
            bool ollama = provider is OllamaCloudTranslationProvider or OllamaLocalTranslationProvider;
            bool apiPipeline = ollama || provider is MyMemoryTranslator;
            if (apiPipeline && original.Mode == SourceMode.Compatibility)
                throw new NotSupportedException("API translation requires Markdown or plain text.");
            var plan = await Task.Run(() => TranslationPlan.Create(original, operation.Token, apiPipeline), operation.Token)
                .ConfigureAwait(false);
            var segments = plan.Edits.Select((edit, id) => new Segment(id, edit.Text,
                ollama ? GetOllamaContext(plan.Edits, id) : null)).ToArray();
            var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(original.Source)));
            pair = new(TranslationCatalog.Canonical(pair.Source), TranslationCatalog.Canonical(pair.Target));
            if (pair.Source != pair.Target && segments.Length > 0 && !qualified.Contains(pair))
                throw new NotSupportedException("This direction is unavailable.");
            var scope = useCache && pair.Source != pair.Target
                ? cloud?.CacheScope ?? (provider as ISessionCacheProvider)?.CacheScope : null;
            var keys = scope == null ? null : segments.Select(segment =>
                SegmentKey.Create(scope, pair, original, plan.Edits[segment.Id], segment.Context, apiPipeline)).ToArray();
            var disk = keys != null && persistence != null ? persistence.Read(keys) : default;
            var ordered = new Segment[segments.Length];
            var missing = new List<Segment>();
            lock (gate)
            {
                foreach (var segment in segments)
                {
                    string? hit;
                    if (keys != null && (disk.Generation != null ? disk.Hits.TryGetValue(segment.Id, out hit) :
                        cache.TryGet(keys[segment.Id], out hit)))
                        ordered[segment.Id] = segment with { Text = hit! };
                    else missing.Add(segment);
                }
            }

            var providerId = scope?.Provider;
            var revision = scope?.Revision;
            if (missing.Count > 0 && pair.Source != pair.Target)
            {
                if (cloud != null)
                    provider = await cloud.AuthorizeAsync(original, pair, plan, hash, missing, operation.Token).ConfigureAwait(false);
                var result = await TranslationBatchRunner.RunWithMetadataAsync(provider!, pair, qualified, missing,
                    operation.Token, operationId).ConfigureAwait(false);
                providerId = result.Provider;
                revision = result.Revision;
                if (scope != null && (scope.Provider != providerId || scope.Revision != revision))
                    throw new InvalidOperationException("Provider cache identity changed during translation.");
                foreach (var segment in result.Segments) ordered[segment.Id] = segment;
            }
            else if (pair.Source == pair.Target) ordered = segments;

            if (scope != null && scope != (cloud?.CacheScope ?? (provider as ISessionCacheProvider)?.CacheScope))
                throw new InvalidOperationException("Cache configuration changed during translation.");
            var completed = new DocumentVariant(original, pair, plan.Reconstruct(original, ordered, operation.Token),
                plan, operationId, hash, providerId, revision, segments.Length - missing.Count,
                ordered.Count(segment => segment.Text != segments[segment.Id].Text));
            lock (gate)
            {
                operation.Token.ThrowIfCancellationRequested();
                if (active != operation || document != original) throw new OperationCanceledException();
                if (disk.Generation != null && missing.Count > 0)
                    persistence!.Store(disk.Generation, keys!, missing.Select(s => ordered[s.Id]));
                else if (keys != null && disk.Generation == null)
                    foreach (var segment in missing) cache.Add(keys[segment.Id], ordered[segment.Id].Text);
                return variant = completed;
            }
        }
        finally
        {
            lock (gate) if (active == operation) active = null;
        }
    }

    private static SegmentContext GetOllamaContext(IReadOnlyList<SourceEdit> edits, int id)
    {
        const int radius = 128;
        var edit = edits[id];
        var before = id > 0 ? edits[id - 1] : null;
        var after = id + 1 < edits.Count ? edits[id + 1] : null;
        return new(before != null && edit.Start - before.Start <= radius ? before.Text : null,
            after != null && after.Start + after.Text.Length - edit.Start - edit.Text.Length <= radius ? after.Text : null);
    }
}
