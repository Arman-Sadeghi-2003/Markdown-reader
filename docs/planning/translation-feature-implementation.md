# API Translation System v2.0 — implementation plan

**Status:** new proposed baseline, 2026-12-28. Documentation reset requested by the owner; AT2 provider implementation approved. The previous T0–T7 roadmap is superseded, not erased. See the [archived plan](../archive/translation-feature-implementation-v1.md), [archived design](../archive/TRANSLATION_SYSTEM_DESIGN_v1.md), and [active design/gates](../design/TRANSLATION_SYSTEM_DESIGN.md).

## Evidence and scope

- Direct PowerShell on the developer's computer: MyMemory returned status 200 and no quota exhaustion for Hello world plus five technical English→Persian sentences: document structure, dependency injection, asynchronous retrieval/cache, cancellation, and code-block preservation. The cache term was less specific. Source similarity is not accuracy; no production qualification or app integration is implied.
- LibreTranslate Cutie failed/timed out and Fedilab returned 403. Do not depend on these mirrors. VPN status, FA→EN, live quota behavior, full-document performance and privacy review remain unverified.
- Remote develop baseline `2ea665d61a158f8cbd88ba4219095bc307d4c6df` records T1 core, mocked Azure/T3 workflow, session and opt-in encrypted SQLite cache and a deferred M2M100 spike. The developer's supplied newer local documentation also reports Google adapter/workflow and structured translation tests. Those are not independently verified in this remote baseline; inspect the actual newer local revision before reuse. No code or past test rerun in this docs update.

## Milestones

The owner approved AT0 discovery and the legacy reuse decisions. AT1 architecture is approved. AT2 is approved. AT3 is approved. AT4 is approved. AT5 is approved. AT6 is approved. AT7 is pending, even when related v1 code exists. Work incrementally; record commit, fixture, expected/actual result and reviewer. Approval of this documentation does not authorize removal of legacy code or automatic progression past acceptance gates.

| ID | Deliverable | Exit evidence | Status |
| --- | --- | --- | --- |
| AT0 | Discovery and legacy assessment | Exact source inventory, provider/network/terms/quota feasibility, explicit reuse decisions and owner approval | Assessment approved; feasibility gates open |
| AT1 | System architecture | Approved provider-neutral contracts, lifecycle, threat model, design and test seams | Approved |
| AT2 | API provider | MyMemory transport, UTF-8 segmentation policy, capability manifest, consent/usage policy and mocked HTTP suite | Approved |
| AT3 | Markdown pipeline | Validated span planning, reconstruction, preserved syntax/anchors/assets, cancellation and stale operation tests | Approved |
| AT4 | Caching and performance | Cache isolation, reuse/invalidation/clear, quota/reservation concurrency, measured bounded performance | Approved |
| AT5 | UI integration | Explicit real API provider and source/target; consent, progress/cancel/error and accessible variant switch | Approved |
| AT6 | Export and structured content | Original/derived export, Markdown Save As, RTL/PDF visual review; structured subset only if qualified | Approved; manual PDF typography review pending |
| AT7 | Release and migration | Bilingual/live/no-VPN tests, terms/privacy, full applicable regressions, rollback and owner sign-off | Pending |

### AT0 — Discovery and legacy assessment

**Assessment basis.** Local `develop` at `e309e99145923990a2a949725bb5c4024a11a4bb` plus uncommitted translation edits, including Google and structured-label source and fixtures. Source snapshot SHA-256: `2203988365e9b66e505475918bb8bd96c50b53429bc16d1d7158ab707bffd704` (sorted repository paths, each followed by NUL and its binary SHA-256, covering the Translation folder, settings XAML/code-behind, MainWindow code-behind, viewer.html, desktop project and TranslationCore tracked/nonignored files). Evidence below is static inspection. Historical test results were not rerun.

| Component and current evidence | Decision and qualification needed |
| --- | --- |
| `TranslationPlan` uses Markdig 0.36.2, source edits and reconstruction for Markdown and plain text. The desktop workflow excludes compatibility mode. | **Reuse** the planner. Verify exact protected spans, anchors and bundled renderer parity before accepting it for v2. |
| `TranslationBatchRunner` and `TranslationCatalog` expose cancellable discovery, qualified directions and ordered segments. `TranslationSession` resolves misses, calls the cloud authorization seam and checks the active operation and original snapshot before commit. | **Adapt** the existing sequence for a versioned direction manifest, consent bound to uncached text, and ordered reassembly of multiple API pieces per segment. |
| `SegmentKey` includes provider, revision, account, pair, options, context hashes and pipeline. The window cache and opt-in encrypted SQLite store use existing platform dependencies. | **Adapt** cache scope to identify the endpoint and epoch. Verify full hits cause no HTTP, disabled/expired entries are skipped, and cache purge leaves quota accounting intact. |
| WPF settings offer a sample demo and Google project workflow. The WebView2 viewer switches variants, exports PDF and uses the host's separate Markdown Save As. `PreviewChecks` and `viewer-export.cjs` supply fixtures. | **Replace** credential-led setup for the v2 path with explicit provider, direction, volume, destination and optional email disclosure. **Reuse** preview/export subject to stale-result, source-alias, asset and mixed RTL/PDF checks. |
| Azure transport, key store and usage ledger; Google v3 adapter and ADC/OAuth workflow. Azure and Google HTTP/policy fixtures exist. | **Defer** both providers. Their billing and credential assumptions do not establish MyMemory quota or consent behavior. |
| `PreviewProvider` serves sample phrases through a mock handler. | **Remove after migration** the production demo entry only after a validated replacement, rollback plan and owner sign-off. Retain the deterministic test seam. |
| `StructuredLabels` and `StructuredChecks` cover allowlisted JSON and simple Mermaid labels. The historical M2M100 CPU spike was deferred. | **Defer** structured translation to AT6 parity and visual checks. Keep native inference outside the API MVP. |

**Missing requirements and risks.** No MyMemory adapter was identified. The proposed GET transport needs a fixed host, redirect rejection, a 500-UTF-8-byte limit per text piece, grapheme-safe splitting, ordering, envelope validation, bounded retries and redacted diagnostics. Persian text can reach the byte limit before the character budget. The design records daily limits of 5,000 characters anonymously and 50,000 with a valid email. Reset time, scope, retry charging and cross-instance accounting remain unverified. Query text and optional email leave the device; retention and acceptable use still require review.

**Feasibility and next actions.** The recorded direct EN→FA smoke supports candidacy only. FA→EN, intended-network access without VPN, bilingual quality and representative document throughput remain unverified. Before accepting feasibility, agree on a representative document size and acceptable wait, estimate requests and daily budget for cache misses, and decide the warning/stop behavior and optional email policy. Review terms and retention, then obtain separate authorization for synthetic network checks in both directions. Record observed access and quota signals without exhausting the service.

**Approval.** The owner approved the AT0 legacy assessment and authorized AT1 architecture only. MyMemory network access, quota behavior, workload, terms/retention and bilingual quality remain explicit qualification gates (V2-03, V2-08 and V2-09). AT1 approval completes V2-01.

### AT1 — System architecture

The [integration decisions](../design/TRANSLATION_SYSTEM_DESIGN.md#at1-integration-decisions) assign ownership across the existing session, runner, catalog, planner, caches and host. Sections 3–5 specify dispatch, failure handling and acceptance scenarios. The owner approved AT1 and authorized AT2 only. AT0 feasibility gates remain open.

### AT2 — Contract and transport

The internal MyMemory adapter implements the shared provider contract with explicit EN-to-FA and FA-to-EN prototype capabilities. Its operation-bound consent callback receives the direction, optional email, uncached UTF-16 units, request count and local budget warning. The caller supplies eligible spans and binds consent to the active document. Desktop selection and document lifecycle integration remain later milestones.

Each GET carries at most 500 UTF-8 bytes of source text. Sequential dispatch, per-attempt reservations, capped Retry-After, two retries, cancellation and response validation apply before returning ordered segments. The per-user SQLite ledger survives cache clears. The rolling 24-hour window and UTF-16 accounting are local safeguards. Provider-reported exhaustion stops the job.

**Validation and approval.** The desktop project built with zero warnings and errors. The isolated mocked checks passed with `dotnet run --project tests/TranslationCore --no-restore -- --mymemory`. They cover encoded requests, both directions, byte boundaries, grapheme handling, consent refusal, ordered reassembly, malformed/oversized replies, transient recovery, ambiguous timeouts, cancellation and competing reservations. The owner approved AT2. Live network, terms, provider accounting, workload and quality qualification remain open.

### AT3 — Markdown translation pipeline

The host can call `TranslationSession.TranslateMyMemoryAsync` with an immutable document snapshot, explicit direction, qualified pairs and consent callback. One operation ID correlates the approved payload, batch reply and validated variant. The API path reuses Markdig span planning and reconstruction with no cache or UI integration. Ambiguous literals may be preserved whole, including recognized identifier casing and Markdown emphasis embedded in paths. Structured fences remain protected. Compatibility mode is unsupported.

The mocked `--mymemory-pipeline` fixture checks exact reconstructed Markdown, protected content excluded from HTTP, segment order, Persian ZWNJ, plain-text CRLF, document identity and retention of the last valid preview after invalid or incomplete replies. Separate cancellation and same-content reload cases reject late results. The owner approved AT3. Broader renderer parity and live provider qualification remain open.

### AT4 — Caching and performance

MyMemory now participates in the existing per-window FIFO and optional Windows-user-encrypted SQLite cache. Cache hits and translated misses pass the same reconstruction and structural validation before publication. The FIFO bounds entries to 4,096 and translated text to one million UTF-16 units. Both stores expire entries at 30 days. The disk store retains its existing 100 MiB encrypted payload budget and generation guard against late writes after a clear. Quota reservations remain separate.

One Windows run of `dotnet run --project tests/TranslationCore --no-restore -- --mymemory-cache` used 24 short Markdown paragraphs separated by protected fences, a deterministic HTTP handler and zero artificial pacing. Timings include local planning, validation and SQLite work. Allocations are process-wide managed allocations during the operation, not peak memory.

| Scenario | Mock GETs | Cache hits | Elapsed | Allocated |
| --- | ---: | ---: | ---: | ---: |
| Cold window | 24 | 0 | 471.7 ms | 1.94 MiB |
| Warm window | 0 | 24 | 2.1 ms | 0.16 MiB |
| One edited paragraph | 1 | 23 | 15.4 ms | 0.18 MiB |
| Cold persistent cache | 24 | 0 | 398.8 ms | 0.88 MiB |
| Reopened persistent cache | 0 | 24 | 10.2 ms | 0.22 MiB |

The fixture asserts request, consent and quota counts, account/direction/configuration isolation, disabled bypass, invalid cached Markdown rejection, expiry and clear during another window's operation. Existing persistent-cache checks also passed for ciphertext corruption and payload eviction. Live latency, throughput and renderer parity remain unverified. The owner approved AT4.

### AT5 — User interface integration

The AT5 MyMemory prototype offered explicit English/Persian directions, optional email, local coverage and quota estimates, progress, cancellation, retry and cache controls. Its mocked WPF and headless Edge fixture passed for refusal, quota exhaustion, cancellation, retry, provider labeling and switching both preview variants. Version 4.0.0.0 removes MyMemory from the provider selector and uses the current WPF settings and Ollama viewer fixtures. AT5 awaits owner approval. Live qualification and broader renderer parity remain open. [Current validation commands](../DEVELOPMENT.md#translation-core-checks)

### AT6 — Export and structured content

The existing PDF exporter renders the selected preview. Markdown Save As writes the validated derived Markdown separately and copies approved relative assets. MyMemory preserves structured fences and the viewer discloses this coverage. Structured-label translation remains deferred.

The historical MyMemory viewer fixture checked original and Persian variants, direction, fragment targets, Mermaid nodes and zoom, PDF downloads, separate Markdown and image copies, original bytes and Save As quota/request counts. The current viewer fixtures cover the Ollama providers. Manual PDF typography review, broader renderer parity and live provider qualification remain pending. [Current export checks](../DEVELOPMENT.md#translation-core-checks)

### AT7 — Qualification and migration

The optional Ollama Cloud adapter has its own mocked checks and usage policy. Live model access, usage reporting, account limits and bilingual technical quality remain open for Ollama Cloud. [Implemented provider](../ARCHITECTURE.md#ollama-cloud-api-provider) · [Targeted checks](../DEVELOPMENT.md#translation-core-checks)

The Ollama Local adapter passed the Windows desktop build, mocked TranslationCore regressions and the headless Edge fixture for original and translated PDF exports. Qualification still requires a running local server and an installed model to verify catalog compatibility, offline inference, cold-start timing and bilingual technical quality. [Implemented provider](../ARCHITECTURE.md#ollama-local-api-provider) · [Targeted checks](../DEVELOPMENT.md#translation-core-checks)

Apply V2-01–V2-10 in the design. Run targeted Windows .NET and Edge checks listed in [development](../DEVELOPMENT.md); rerun full relevant regressions for the migration. Retain historical results separately. Run authorized synthetic live cases in both directions and intended network, human bilingual review, quota and privacy/terms review, then owner acceptance. Only then propose removal of superseded production paths and an explicit rollback plan; do not erase old evidence. Update UI/user and architecture documentation with actual shipped behavior.

## Development workflow

Use `feature/api-translation-v2` for the reset. Keep develop/main intact during review. Record documentation and application updates in CHANGELOG Unreleased, and keep [IFR-004](../ISSUE_FEATURE_REGISTER.md#ifr-004-provider-neutral-document-translation) current. No implementation gate is satisfied by this document alone.
