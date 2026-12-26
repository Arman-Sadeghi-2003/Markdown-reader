# Document translation implementation plan

**Status: proposed.** Reviewed against Markdown Reader 3.0.3.1. The design fits the existing host/viewer split. The first release is feasible enough to prototype, conditional on parser parity, access to a suitable Azure account, and multilingual qualification with primary English ↔ Persian quality review. Native inference has a separate feasibility gate. This review covers repository integration. Provider availability, model quality, licensing and performance still need verification against the exact release candidates. [Design and acceptance criteria](../design/TRANSLATION_SYSTEM_DESIGN.md)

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

### T1 — Build and test the core with a fake provider

Include provider capability and language discovery contracts, BCP 47 mappings, a versioned qualification catalog, pair validation, refresh/expiry and unavailable-state tests. Fake providers must exercise asymmetric pairs, script variants and unsupported detection.

1. Add host-owned session, plan, segment, provider, result, error and variant contracts. Bind each operation to source hash, document ID, revision, provider and options. Cancel superseded work. Publish only a fully validated result for the active viewer.
2. Extract visible prose, headings, lists, table cells, link labels and alt text. Preserve code, identifiers, destinations, numbers, math, raw HTML and front matter. Plan non-overlapping edits, escape replacements for their context and apply in reverse offset order. Handle plain text separately. Keep compatibility translation gated on normalized-copy parity.
3. Validate response IDs, token multiplicity, allowed ordering, structural fingerprints and local fragment targets. Report excluded spans. Reject unexpected structure or destinations. Keep the original and last valid variant available on failure.
4. Exercise cancellation, changed and unchanged F5 reloads, file switches, navigation and window closure. Bound input, segment count, expansion and deadlines. Test missing, duplicated and stale replies with a deterministic fake. Compare source-file hashes after success, failure and cancellation.

### T2 — Integrate Azure and control usage

1. Add a reusable host-side HTTP adapter with approved HTTPS endpoints, credential-safe redirect handling, user-scoped credential storage, rotation and removal. Start with one target. Discover and cache provider capabilities without sending document text, intersect with the qualification catalog, and reject unsupported pairs before translation. Resolve uncertain source language explicitly and short-circuit known same-language requests.
2. Before network activity, show eligible coverage, exclusions and estimated uncached characters. Bind consent to document revision, provider and target. Include language detection in this rule. Use a separately consented synthetic configuration check.
3. Count Unicode code points, split at safe sentence/grapheme boundaries and pace batches within verified limits. Implement the proposed 20,000-code-point/100-segment batch caps, one in-flight request and 1.8M monthly local budget subject to T0 approval. Reserve usage before every attempt and retain ambiguous timeout charges. Keep budget accounting independent of optional translation persistence.
4. Mock authentication errors, quota exhaustion, Retry-After, transient errors, cancellation and malformed results. Bound retries and total duration. Check that logs, bridge payloads and cache contain no credentials. Gate on an explicitly consented synthetic live test in each mandatory EN↔FA direction, smoke cases for additional advertised pairs, and successful no-network viewing.

### T3 — Connect the viewer, export and Save As

1. Add accessible Translate controls, searchable provider-driven source/target selection (all qualified pairs, Auto only when supported), coverage, progress, cancel and retry. Keep reading responsive. Validate message schema, size, origin and active operation on both request and reply. Keep existing CSP and sanitizer behavior.
2. Toggle original and completed translation locally. Apply target language and direction while retaining manual override. Verify Persian ZWNJ, combining marks, embedded LTR code, table order, keyboard navigation and screen reader labels. Qualify additional languages from the first release using script, shaping, font, line-breaking, Markdown and PDF fixtures; disable failing pairs and retain evidence.
3. Export the active validated variant through the existing PDF snapshot path after assets settle. Include target language in the filename and disclose rasterized RTL text. Save translated Markdown as UTF-8 via atomic Save As, reject source aliases and confirm replacement of existing destinations. Apply the approved asset-copy or rebasing policy.
4. Test switching files during translation, returning from an external page, zoomed diagrams, missing figures, cross-directory saves and exports with network disabled. Compare source bytes and visually inspect PDFs for mandatory EN↔FA and each additional advertised language.

### T4 — Deliver caching in two increments

1. **MVP:** Cache validated segments in memory. Key by source, context, language pair, provider/model or epoch, account, glossary/options and parser/pipeline version. Revalidate hits. Test zero network requests on full hits and invalidation on any relevant key change.
2. **Later opt-in:** Add transactional per-user SQLite storage with user-scoped DPAPI payload encryption, bounded LRU, expiry, clear and disabled modes. Keep credentials and raw paths out of storage. Test corruption recovery, isolation, expiry, clearing and bypass. Release persistent storage only after privacy review.

### T5 — Qualify the optional offline provider

1. Pin a licensed M2M100 export, tokenizer, vocabulary and generation configuration. Inventory graphs, external weights, hashes and notices. Build explicit import/download, verification, atomic activation, rollback and removal.
2. Implement tokenizer and encoder/decoder execution, forced target token, bounded generation, EOS and cancellation. Compare token IDs and greedy output with a pinned reference on 100 bilingual cases. Evaluate worker isolation, native faults and resource release.
3. On clean Windows x64 without network, Python or GPU, benchmark 1k/10k/50k characters on 8 GB and 16 GB CPU systems. Record cold/warm times, disk and peak memory. Design targets on the reference 4-core/16 GB system are 10k characters within 120 seconds, incremental RAM below 4 GB and cancellation acknowledgement within two seconds. Reject tampered bundles. Defer the provider if parity, quality or approved resource targets fail.

### T6 — Expand structured content coverage

1. Patch allowlisted priority and roadmap fields. Preserve levels, canonical ratings, IDs, order and unknown fields. Test localized label collisions and renderer behavior.
2. Support explicit quoted flowchart labels first. Parse and render with the bundled Mermaid version, compare topology, and preserve identifiers, directives, styles and destinations. Leave ambiguous diagrams intact and report exclusions.
3. Verify keyboard controls, zoom, pan, strict rendering and PDF layout against the original fixtures before advertising each construct.

### T7 — Extend the stable core

1. Evaluate Google and Ollama separately for capability discovery, privacy, licensing, limits and quality. Reuse the provider contract and require explicit selection. Test each adapter independently with the shared conformance suite.
2. Add side-by-side preview with independent direction, accessible focus and clear export selection. Verify switching views incurs no provider calls. Extend the already multilingual MVP catalog as new provider capabilities and qualification evidence become available.

## Release evidence

Use the design’s acceptance matrix as the test index. For MVP collect AC01–AC24 (AC24 for disabled cache), AC27–AC29, AC33 and AC38–AC44. Add AC25–AC26 for persistence, AC30–AC32 for structured translation and AC34–AC37 for native inference. Record test inputs, build/provider revision, expected and actual results, reviewer and disposition for each applicable criterion.

For each shipping provider supporting the mandatory English ↔ Persian pairs, have two bilingual reviewers score 100 synthetic technical segments per direction, adjudicate differences and retain the results. The proposed threshold is at least 90% scoring 4/5 or higher for adequacy, zero critical meaning reversals or changed protected values, and all structural checks passing. For every additional advertised pair, retain synthetic smoke and risk-based semantic review evidence plus per-language preview/Markdown/PDF qualification results; do not advertise unqualified pairs. Update the user guide, architecture, development procedures, dependency notices, issue register and changelog for the scope actually shipped.

## Implementation checklist

- [ ] T0 — Approve scope, parser evidence, Azure feasibility, dependencies and asset policy.
- [ ] T1 — Pass fake-provider structural, lifecycle, cancellation and stale-result tests.
- [ ] T4 MVP — Verify session hits, key invalidation and disabled-cache behavior.
- [ ] T2 — Pass consent, credential, budget, retry, dynamic catalog/pair validation and multilingual Azure smoke tests.
- [ ] T3 — Verify accessible multilingual preview, per-language PDF qualification, safe Save As and original-file integrity.
- [ ] MVP — Review acceptance evidence, mandatory EN↔FA scores, qualified multilingual catalog and existing viewer regressions; record owner acceptance and release documentation.
- [ ] T4 advanced — Verify opt-in persistence, isolation, recovery, expiry and clear.
- [ ] T5 — Record offline parity, bundle integrity, quality and hardware benchmarks; accept or defer.
- [ ] T6 — Pass structured-block, diagram topology, interaction and export fixtures.
- [ ] T7 — Qualify each additional adapter, language and side-by-side view before release.
