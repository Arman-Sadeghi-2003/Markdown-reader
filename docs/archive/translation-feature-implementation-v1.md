# Document translation implementation plan

> Historical v1 roadmap and implementation evidence. See [active API-first v2 plan](../planning/translation-feature-implementation.md). Old milestones and defaults are not v2 completion evidence.

**Status: proposed.** Reviewed against Markdown Reader 3.0.3.1. The design fits the existing host/viewer split. The first release is feasible enough to prototype, conditional on parser parity, access to a suitable Azure account, and multilingual qualification with primary English ↔ Persian quality review. Native inference has a separate feasibility gate. This review covers repository integration. Provider availability, model quality, licensing and performance still need verification against the exact release candidates. [Design and acceptance criteria](TRANSLATION_SYSTEM_DESIGN_v1.md)

## What the current application provides

| Integration point | Evidence in 3.0.3.1 | Work needed |
| --- | --- | --- |
| Document lifecycle | The [WPF host](../../MarkdownReader/MainWindow.xaml.cs) decodes files, checks current requests and sends text and an image document ID to the viewer. | Retain an immutable decoded snapshot, revision and hash. Track translation independently of image requests. |
| Host boundary | The host already validates image messages against the trusted viewer. [Image loader](../../MarkdownReader/DocumentImages.cs) | Add typed, bounded translation messages and recheck identity at completion. Keep credentials, paths and HTTP in C#. |
| Markdown fidelity | The [renderer](../../MarkdownReader/Web/js/markdown-renderer.js) uses bundled Marked and sanitizes output. [Configuration](../../MarkdownReader/Web/js/config.js) supplies heading IDs. | Prove a host parser can identify safe edit spans and preserve anchors in this actual viewer. |
| Preview and export | The [viewer](../../MarkdownReader/Web/viewer.html) has preview and direction controls. The [PDF exporter](../../MarkdownReader/Web/js/pdf-export.js) snapshots rendered content. | Add variant selection, target direction and safe Markdown Save As. Retain the original directory as the preview asset base. |
| Dependencies | The [desktop project](../../MarkdownReader/MarkdownReader.csproj) targets .NET 10/WPF and references WebView2. | Audit and pin parser, storage and inference dependencies as their phases enter scope. |

## Delivery order

The MVP requires T0 through T3 and the session-cache portion of T4. Start session-cache work after T1 so the T2 consent estimate can exclude hits. T5 research can start after T0, with integration after T1. T6 depends on T1 and T3. T7 follows a stable core. At each gate, retain fixture results, outstanding decisions and owner acceptance before advancing the dependent work.

### T0 — Approve scope and prove the integration points

1. Confirm provider-driven multilingual MVP, mandatory English ↔ Persian QA, language/pair qualification policy, user-owned Azure credentials, session cache defaults, eligible constructs, usage budget, Save As asset policy and the acceptance thresholds in the design. Register the feature after implementation approval.
2. Build a multilingual structural corpus with mandatory English/Persian cases and representative additional scripts with duplicate headings, fragments, mixed scripts, tables, task lists, fences, figures, reference links and flattened exports. Run Markdig source-span probes against the bundled Marked rendering. Record safe constructs and exclusions.
3. Verify current Azure language catalog, pair restrictions, detection capability, metadata/API version, account availability, endpoint, terms, pricing and quota for the intended resource. Audit exact package versions, transitive dependencies, redistribution rights and notices against the design references.
4. Proceed when the owner accepts the scope and evidence. If a construct fails parity, document the exclusion and its effect on coverage before approving the MVP.

#### T0 evidence and decision record

**Defaults approved.** Use Azure Translator v3 with user-owned credentials and F0 as the intended tier. The region is pending developer confirmation. Discover provider languages and expose qualified directions, with mandatory English ↔ Persian QA. Use session-only caching by default, a 1.8M-character monthly local budget, and explicit copying of referenced, loader-approved assets with destination conflict confirmation for cross-directory Save As. The developer authorized T1 with the fake provider.

##### Reproduce the parser probe

From the repository root, run `dotnet build tests/TranslationSpike/TranslationSpike.csproj -p:RestoreLockedMode=true`, then `node tests/TranslationSpike/verify.cjs`. The [isolated probe](../../tests/TranslationSpike/Program.cs) edits literal spans in a synthetic multilingual fixture and the [comparison](../../tests/TranslationSpike/verify.cjs) renders both versions with the bundled Marked and actual heading configuration. Both build and comparison passed.

The fixture proves selected heading, task, table, link-label and alt-text edits preserve expected HTML, including duplicate Persian heading IDs, checked state, figure path, reference destination and fenced code. Padded pipe cells require checking the literal against the bounded source slice. Unicode fragments render percent-encoded. The fragment rewrite uses an explicit fixture mapping. General anchor mapping, compatibility-mode normalization, structured fences, visual PDF and language quality remain separate gates. Preserve flattened text and unsupported constructs until qualified.

Markdig 0.36.2 is pinned for the experiment. Its NuGet manifest declares BSD-2-Clause and the [lockfile](../../tests/TranslationSpike/packages.lock.json) records the package hash and no transitive packages for this target. The NuGet advisory check including transitive packages reported no known vulnerable packages. Before shipping any version, retain its copyright, license conditions and disclaimer in distribution notices and rerun the audit. T1 now uses the same pinned parser in the desktop project and includes its upstream license notice.

##### Azure feasibility and remaining decisions

The public v3 translation metadata request returned 156 language entries during the probe. Discovery requires no credential or document. Use translation metadata for language candidates, verify direction and detection support separately, and test the qualified subset. Microsoft also documents a newer GA API with breaking schemas. Use the approved v3 contract. Changing API versions requires a compatibility review. [Languages contract](https://learn.microsoft.com/en-us/azure/ai-services/translator/text-translation/reference/v3/languages) · [API version overview](https://learn.microsoft.com/en-us/azure/ai-services/translator/text-translation/overview)

Published F0 includes 2M characters monthly. The hourly sliding limit is separate. Translate accepts up to 1,000 entries and 50,000 characters across targets per request. Confirm the pending region, actual F0 resource, endpoint, remaining budget and applicable terms before a synthetic live translation. No account-specific check or translation request was performed. [Pricing](https://azure.microsoft.com/en-us/pricing/details/translator/) · [Limits](https://learn.microsoft.com/en-us/azure/ai-services/translator/service-limits)

For each candidate pair, record provider version, canonical tags, available directions/detection, script and font evidence, preview/PDF result, semantic reviewer and disposition. Require the design’s full two-reviewer gate for English ↔ Persian. Fixture coverage alone qualifies no pair. The pending region gates live resource verification. Offline T1 work can proceed.

### T1 — Build and test the core with a fake provider

**Implemented and tested offline.** The host builds bounded source-span plans for plain text and supported Markdown literals in headings, lists, emphasis, tables, direct links and image descriptions. It reconstructs a derived variant, checks the parsed structure and records preserved source ranges, source hash, operation ID and provider revision. Local fragment links keep their original heading targets. Reference-style labels, mixed literals outside the supported prose grammar, code, HTML and compatibility input are conservatively retained. No placeholder substitution is used. Catalog tests cover versioned provider qualification, canonical tags, asymmetric directions, script variants, detection restrictions, forced refresh, expiry and unavailable discovery. Window-open, reload, departure and close paths invalidate the session. A ten-minute deadline bounds provider waits.

Evidence: the offline batch/session suite passed, including original-file integrity, invalid markup, scope changes and late replies; the T0 bundled-Marked fixture passed separately. The desktop solution built with zero warnings. Interactive viewer controls, release language qualification and live translation are later gates.

Include provider capability and language discovery contracts, BCP 47 mappings, a versioned qualification catalog, pair validation, refresh/expiry and unavailable-state tests. Fake providers must exercise asymmetric pairs, script variants and unsupported detection.

1. Add host-owned session, plan, segment, provider, result, error and variant contracts. Bind each operation to source hash, document ID, revision, provider and options. Cancel superseded work. Publish only a fully validated result for the active viewer.
2. Extract visible prose, headings, lists, table cells, link labels and alt text. Preserve code, identifiers, destinations, numbers, math, raw HTML and front matter. Plan non-overlapping edits, escape replacements for their context and apply in reverse offset order. Handle plain text separately. Keep compatibility translation gated on normalized-copy parity.
3. Validate response IDs, token multiplicity, allowed ordering, structural fingerprints and local fragment targets. Report excluded spans. Reject unexpected structure or destinations. Keep the original and last valid variant available on failure.
4. Exercise cancellation, changed and unchanged F5 reloads, file switches, navigation and window closure. Bound input, segment count, expansion and deadlines. Test missing, duplicated and stale replies with a deterministic fake. Compare source-file hashes after success, failure and cancellation.

### T2 — Integrate Azure and control usage

**Implemented and validated with mocked requests.** Each cloud job requests a host decision for its document ID, source hash, provider and pair before discovery or translation. The disclosure includes eligible segments, preserved ranges, estimated code points and an 80% budget warning. Current-user DPAPI protects the replaceable/deletable key. The local UTC-month ledger reserves before each attempt, including retries and ambiguous timeouts, with a default 1.8M ceiling. An exclusive file lease serializes requests across instances sharing the ledger. Pacing uses 2.1 ms per submitted code point. Retries honor Retry-After or bounded exponential backoff with jitter, at most twice within the session deadline. The region remains pending. T3 owns the interactive consent and settings controls. A separately authorized live bilingual check and actual resource verification remain release gates.

1. Add a reusable host-side HTTP adapter with approved HTTPS endpoints, credential-safe redirect handling, user-scoped credential storage, rotation and removal. Start with one target. Discover and cache provider capabilities without sending document text, intersect with the qualification catalog, and reject unsupported pairs before translation. Resolve uncertain source language explicitly and short-circuit known same-language requests.
2. Before network activity, show eligible coverage, exclusions and estimated uncached characters. Bind consent to document revision, provider and target. Include language detection in this rule. Use a separately consented synthetic configuration check.
3. Count Unicode code points, split at safe sentence/grapheme boundaries and pace batches within verified limits. Implement the proposed 20,000-code-point/100-segment batch caps, one in-flight request and 1.8M monthly local budget under the approved T0 defaults. Reserve usage before every attempt and retain ambiguous timeout charges. Keep budget accounting independent of optional translation persistence.
4. Mock authentication errors, quota exhaustion, Retry-After, transient errors, cancellation and malformed results. Bound retries and total duration. Check that logs, bridge payloads and cache contain no credentials. Gate on an explicitly consented synthetic live test in each mandatory EN↔FA direction, smoke cases for additional advertised pairs, and successful no-network viewing.

### T3 — Connect the viewer, export and Save As

**Mock workflow implemented.** The native dialog offers searchable English ↔ Persian mock directions, document-specific consent, eligible segment estimates, progress, cancellation and retry. A deterministic in-memory HTTP handler translates known phrases and retains other text. The viewer shows how many segments changed, switches variants locally, applies target direction and exports the active variant via the existing PDF snapshot. Save As writes a separate UTF-8 Markdown file atomically, rejects original-file aliases and offers cross-directory copies of supported referenced figures. Conflicting assets require a different destination. Region remains pending.

Validation: the offline .NET suite checks mock translations, progress, Markdown and asset output, declined copies and source preservation. A headless Edge integration test loads the bundled viewer, switches from Persian back to the original and produces both PDF files. Human screen-reader, shaping and per-language PDF visual qualification remain release acceptance tasks.

1. Add accessible Translate controls, searchable provider-driven source/target selection (all qualified pairs, Auto only when supported), coverage, progress, cancel and retry. Keep reading responsive. Validate message schema, size, origin and active operation on both request and reply. Keep existing CSP and sanitizer behavior.
2. Toggle original and completed translation locally. Apply target language and direction while retaining manual override. Verify Persian ZWNJ, combining marks, embedded LTR code, table order, keyboard navigation and screen reader labels. Qualify additional languages from the first release using script, shaping, font, line-breaking, Markdown and PDF fixtures; disable failing pairs and retain evidence.
3. Export the active validated variant through the existing PDF snapshot path after assets settle. Include target language in the filename and disclose rasterized RTL text. Save translated Markdown as UTF-8 via atomic Save As, reject source aliases and confirm replacement of existing destinations. Apply the approved asset-copy or rebasing policy.
4. Test switching files during translation, returning from an external page, zoomed diagrams, missing figures, cross-directory saves and exports with network disabled. Compare source bytes and visually inspect PDFs for mandatory EN↔FA and each additional advertised language.

### T4 — Deliver caching in two increments

1. **MVP:** Cache validated segments in memory. Key by source, context, language pair, provider/model or epoch, account, glossary/options and parser/pipeline version. Revalidate hits. Test zero network requests on full hits and invalidation on any relevant key change.
2. **Implemented opt-in:** Per-user SQLite stores DPAPI-encrypted validated payloads, opaque keys and timestamps. The default remains session-only. Entries expire after 30 days and least-recently-used entries are evicted above 100 MiB of encrypted payload. Mock HTTP tests passed across fresh sessions, at expiry, after clearing, and with damaged ciphertext or a corrupt database. Tests also cover disabled-cache bypass and clear during an outstanding generation. Privacy review remains a release gate.

### T5 — Qualify the optional offline provider

**Tokenizer parity verified for 100 synthetic cases.** The isolated .NET spike matched Transformers input IDs on 50 English and 50 Persian inputs, including the language prefix and EOS. Applying the pinned SentencePiece normalization table raised the match count from 90 to 100. The corpus includes ZWNJ, punctuation, mixed scripts and numbers. See [the runner and corpus](../../tests/OfflineParity).

**Feasibility decision: defer the current FP32 offline provider.** On the same 100 cases the native decoder matched all PyTorch greedy token sequences, EOS positions and decoded strings (50/50 per direction). The worker uses four CPU threads, uncached full-prefix decoding and explicit loading of the pinned x64 ONNX Runtime 1.23.2 DLL. A modified configuration was rejected before graph loading. The Azure region remains pending.

| Local benchmark | Measured result |
| --- | --- |
| Host | Windows x64, Core i5-13600K, approximately 32 GB RAM |
| Cold graph initialization | 4.29 s (excludes asset hashing and tokenizer setup) |
| Warm bilingual workload | 1,011 input characters across 57 segments in 15.43 s |
| 10,000-character gate | 8,027 characters processed in 120.18 s; early stop |
| Peak worker working set | 3,659,870,208 bytes (3.41 GiB) |

The two FP32 graphs total 2,994,042,181 bytes. The local worker missed the latency target, so the spike stopped before the 50k workload. Clean 8/16 GB machine qualification, timed cancellation, bilingual human review and end-user model installation remain outstanding if a faster candidate is considered. This evidence closes the spike with a deferral and keeps the optional provider out of the desktop release.


1. Pin a licensed M2M100 export, tokenizer, vocabulary and generation configuration. Inventory graphs, external weights, hashes and notices. Build explicit import/download, verification, atomic activation, rollback and removal.
2. Implement tokenizer and encoder/decoder execution, forced target token, bounded generation, EOS and cancellation. Compare token IDs and greedy output with a pinned reference on 100 bilingual cases. Evaluate worker isolation, native faults and resource release.
3. On clean Windows x64 without network, Python or GPU, benchmark 1k/10k/50k characters on 8 GB and 16 GB CPU systems. Record cold/warm times, disk and peak memory. Design targets on the reference 4-core/16 GB system are 10k characters within 120 seconds, incremental RAM below 4 GB and cancellation acknowledgement within two seconds. Reject tampered bundles. Defer the provider if parity, quality or approved resource targets fail.

### T6 — Expand structured content coverage

The offline English → Persian fixture passes for top-level JSON priority bars and roadmaps and a conservative flowchart subset. Priority labels, milestone titles and descriptions, and quoted rectangular node labels are eligible. Reconstruction preserves surrounding source, including unknown JSON fields. A translated priority-label collision fails validation before the variant is published.

Run `dotnet run --project tests/TranslationCore` followed by `node tests/TranslationCore/viewer-export.cjs`. The latter uses the mock session's actual Markdown, renders both variants with bundled Mermaid, checks the two nodes and connecting edge, exercises zoom, arrow-key pan and reset, and exports both PDFs. It checks PDF image presence; visual page layout has not been manually reviewed. Flowcharts containing directives, styles, click destinations, unsupported shapes or edge syntax stay intact as a whole. Azure region selection remains pending.

1. Patch allowlisted priority and roadmap fields. Preserve levels, canonical ratings, IDs, order and unknown fields. Test localized label collisions and renderer behavior.
2. Support explicit quoted flowchart labels first. Parse and render with the bundled Mermaid version, compare topology, and preserve identifiers, directives, styles and destinations. Leave ambiguous diagrams intact and report exclusions.
3. Verify keyboard controls, zoom, pan, strict rendering and PDF layout against the original fixtures before advertising each construct.

### T7 — Extend the stable core


- [x] Implement the internal Google Cloud Translation Advanced v3 adapter and verify its HTTP contract with an injected mock. The fixture checks directional discovery, explicit and automatic source selection, bearer authentication, plain-text payloads, segment ordering, malformed results, HTTP 429, cancellation and request bounds. Run `dotnet run --project tests/TranslationCore --no-restore` after restoring dependencies. [Discovery API](https://cloud.google.com/translate/docs/reference/rest/v3/projects.locations/getSupportedLanguages) and [translation API](https://cloud.google.com/translate/docs/reference/rest/v3/projects.locations/translateText).
- [x] Add an explicit desktop Google provider choice, project entry, OAuth token acquisition from user Application Default Credentials and consent for each document operation. Mocked workflow tests cover a declined request, a document switch during consent, successful token exchange and preview reconstruction, and failed sign-in preserving the previous preview.
- [ ] Complete the Google service terms, privacy and billing review and live English ↔ Persian qualification before release. Azure F0 region selection remains pending.

1. Evaluate Google and Ollama separately for capability discovery, privacy, licensing, limits and quality. Reuse the provider contract and require explicit selection. Test each adapter independently with the shared conformance suite.
2. Add side-by-side preview with independent direction, accessible focus and clear export selection. Verify switching views incurs no provider calls. Extend the already multilingual MVP catalog as new provider capabilities and qualification evidence become available.

## Release evidence

Use the design’s acceptance matrix as the test index. For MVP collect AC01–AC24 (AC24 for disabled cache), AC27–AC29, AC33 and AC38–AC44. Add AC25–AC26 for persistence, AC30–AC32 for structured translation and AC34–AC37 for native inference. Record test inputs, build/provider revision, expected and actual results, reviewer and disposition for each applicable criterion.

For each shipping provider supporting the mandatory English ↔ Persian pairs, have two bilingual reviewers score 100 synthetic technical segments per direction, adjudicate differences and retain the results. The proposed threshold is at least 90% scoring 4/5 or higher for adequacy, zero critical meaning reversals or changed protected values, and all structural checks passing. For every additional advertised pair, retain synthetic smoke and risk-based semantic review evidence plus per-language preview/Markdown/PDF qualification results; do not advertise unqualified pairs. Update the user guide, architecture, development procedures, dependency notices, issue register and changelog for the scope actually shipped.

## Implementation checklist

- [x] T0 defaults approved and parser spike recorded.
- [ ] Verify the actual Azure F0 resource after the developer confirms the region.
- [x] T1 — Pass fake-provider structural, lifecycle, cancellation and stale-result tests.
- [x] T4 MVP — Verified full and partial session hits, key invalidation, disabled-cache bypass and window isolation with offline regression tests.
- [x] T2 offline — Exercise consent, credential rotation/removal, local quota, pacing and retry behavior with mocked HTTP.
- [ ] T2 live acceptance — Confirm region and resource, then run separately consented synthetic bilingual checks.
- [x] T3 mock workflow — Language selection, consent, progress/cancel, variant switching, PDF and Markdown Save As.
- [ ] Release qualification — Human accessibility review and per-language visual PDF checks.
- [ ] MVP — Review acceptance evidence, mandatory EN↔FA scores, qualified multilingual catalog and existing viewer regressions; record owner acceptance and release documentation.
- [x] T4 advanced — Verify opt-in persistence, isolation, recovery, expiry and clear.
- [x] T5 feasibility decision — Defer the FP32 full-prefix candidate after exact bilingual parity, a bundle rejection test and a local CPU latency miss. Clean-machine and human quality qualification are still required for any shipping candidate.
- [x] T6 — Pass offline fixtures for priority bars, roadmaps and quoted rectangular flowchart nodes, including preview, diagram interaction and PDF export.
- [ ] T7 — Qualify each additional adapter, language and side-by-side view before release.
