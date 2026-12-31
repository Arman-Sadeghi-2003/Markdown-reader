using System.IO;

namespace MarkdownReader.Translation;

internal sealed record LanguagePair(string Source, string Target);
internal sealed record ProviderCapabilities(string ProviderId, string Revision,
    IReadOnlySet<LanguagePair> Pairs, bool SupportsDetection);
internal sealed record SegmentContext(string? Before, string? After);
internal sealed record Segment(int Id, string Text, SegmentContext? Context = null);
internal sealed record TranslationBatch(Guid OperationId, LanguagePair Pair, IReadOnlyList<Segment> Segments);
internal sealed record BatchReply(Guid OperationId, IReadOnlyList<Segment> Segments);

internal interface ITranslationProvider
{
    Task<ProviderCapabilities> DiscoverAsync(CancellationToken cancellation);
    Task<BatchReply> TranslateAsync(TranslationBatch batch, CancellationToken cancellation);
}

internal static class TranslationBatchRunner
{
    // Segments are eligible text selected by the host. Results still require
    // context-specific escaping and structural validation before rendering.
    internal static async Task<IReadOnlyList<Segment>> RunAsync(ITranslationProvider provider,
        LanguagePair pair, IReadOnlySet<LanguagePair> qualifiedPairs,
        IReadOnlyList<Segment> segments, CancellationToken cancellation)
        => (await RunWithMetadataAsync(provider, pair, qualifiedPairs, segments, cancellation)
            .ConfigureAwait(false)).Segments;

    internal sealed record ValidatedBatch(IReadOnlyList<Segment> Segments, Guid Id, string? Provider, string? Revision);

    internal static async Task<ValidatedBatch> RunWithMetadataAsync(ITranslationProvider provider,
        LanguagePair pair, IReadOnlySet<LanguagePair> qualifiedPairs,
        IReadOnlyList<Segment> segments, CancellationToken cancellation, Guid? operationId = null)
    {
        cancellation.ThrowIfCancellationRequested();
        pair = new(TranslationCatalog.Canonical(pair.Source), TranslationCatalog.Canonical(pair.Target));
        var input = segments.ToArray();
        if (input.Length > 10_000 || input.Select(s => s.Id).Distinct().Count() != input.Length)
            throw new ArgumentException("Invalid segment count or duplicate segment ID.", nameof(segments));
        if (pair.Source == pair.Target || input.Length == 0)
            return new(input, operationId ?? Guid.NewGuid(), null, null);

        var capabilities = await provider.DiscoverAsync(cancellation).WaitAsync(cancellation).ConfigureAwait(false);
        cancellation.ThrowIfCancellationRequested();
        if (!qualifiedPairs.Contains(pair) || !capabilities.Pairs.Contains(pair) ||
            (pair.Source == "auto" && !capabilities.SupportsDetection))
            throw new NotSupportedException("This translation direction is unavailable.");

        var request = new TranslationBatch(operationId ?? Guid.NewGuid(), pair, Array.AsReadOnly(input));
        var reply = await provider.TranslateAsync(request, cancellation).WaitAsync(cancellation).ConfigureAwait(false);
        cancellation.ThrowIfCancellationRequested();
        if (reply.OperationId != request.OperationId || reply.Segments.Count != input.Length)
            throw new InvalidDataException("Translation reply does not match the request.");
        var byId = new Dictionary<int, Segment>();
        foreach (var segment in reply.Segments)
            if (string.IsNullOrWhiteSpace(segment.Text) || !byId.TryAdd(segment.Id, segment))
                throw new InvalidDataException("Empty translation or duplicate result ID.");
        var ordered = input.Select(s => byId.TryGetValue(s.Id, out var result) ? result :
            throw new InvalidDataException("Missing translation result.")).ToArray();
        return new(ordered, request.OperationId, capabilities.ProviderId, capabilities.Revision);
    }
}
