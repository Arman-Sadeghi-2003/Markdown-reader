using System.Globalization;
using System.IO;

namespace MarkdownReader.Translation;

internal sealed record LanguageQualification(string Version, string ProviderId, string ProviderRevision,
    IReadOnlySet<LanguagePair> Pairs);

// One catalog per configured provider and qualification release. Discovery is metadata-only.
internal sealed class TranslationCatalog(ITranslationProvider provider, LanguageQualification qualification,
    TimeSpan lifetime, TimeProvider clock) : ITranslationProvider
{
    private readonly SemaphoreSlim refreshLock = new(1);
    private ProviderCapabilities? current;
    private DateTimeOffset expires;

    internal static string Canonical(string tag) =>
        tag.Equals("auto", StringComparison.OrdinalIgnoreCase) ? "auto" : CultureInfo.GetCultureInfo(tag).Name;

    public Task<ProviderCapabilities> DiscoverAsync(CancellationToken cancellation) =>
        GetAsync(false, cancellation);

    internal Task<ProviderCapabilities> RefreshAsync(CancellationToken cancellation) =>
        GetAsync(true, cancellation);

    private async Task<ProviderCapabilities> GetAsync(bool refresh, CancellationToken cancellation)
    {
        await refreshLock.WaitAsync(cancellation).ConfigureAwait(false);
        try
        {
            if (!refresh && current != null && clock.GetUtcNow() < expires) return current;
            current = null;
            var found = await provider.DiscoverAsync(cancellation).WaitAsync(cancellation).ConfigureAwait(false);
            if (found.ProviderId != qualification.ProviderId || found.Revision != qualification.ProviderRevision)
                throw new InvalidDataException("Provider qualification is unavailable for this revision.");
            static LanguagePair Normalize(LanguagePair pair) => new(Canonical(pair.Source), Canonical(pair.Target));
            var pairs = found.Pairs.Select(Normalize).Intersect(qualification.Pairs.Select(Normalize))
                .Where(pair => pair.Source != "auto" || found.SupportsDetection).ToHashSet();
            current = found with { Pairs = pairs };
            expires = clock.GetUtcNow() + lifetime;
            return current;
        }
        finally { refreshLock.Release(); }
    }

    public Task<BatchReply> TranslateAsync(TranslationBatch batch, CancellationToken cancellation) =>
        provider.TranslateAsync(batch, cancellation);
}
