# Issue and feature register

Record newly discovered issues and bugs here after verification and explicit
developer approval, following [AGENTS.md](../AGENTS.md). Developer-approved feature
requests may also be tracked here. Historical findings remain in [the archive](archive/LEGACY_ISSUES.md).

## Entries

### IFR-001: Windows Explorer association is registered only for .md

- Type: Bug
- Priority: P2 (proposed)
- Status: Implemented in source; packaged Explorer acceptance test pending
- Affected area: Windows Explorer file associations, first-launch registration, installer integration
- Impact: `.markdown`, `.mdown`, and `.mkd` are supported by the reader but do not receive equivalent Explorer association registration.
- Developer approval: User request in this conversation on 2026-12-25 to register the issue in project documentation and GitHub.
- Implementation approval: Developer explicitly approved the proposed four-extension fix, testing, issue update, and changelog in this conversation.
- GitHub issue: [#4](https://github.com/Arman-Sadeghi-2003/Markdown-reader/issues/4)
- Tracking branch: `refactor/documentation-v1`

#### Evidence or reproduction steps (before the fix)

1. `MarkdownReader/MainWindow.xaml.cs` explicitly accepts `.md`, `.markdown`, `.mdown`, `.mkd`, and `.txt` via `SupportedExtensions`; the Open File dialog also lists them.
2. `MarkdownReader/FileAssociation.cs` defines a single `Extension = ".md"`, and `Register()` creates a registry extension mapping for only that constant.
3. `MarkdownReader/App.xaml.cs` requests user consent before registration on first launch. The source does not prove that the installer overrides Windows defaults; actual Explorer behavior should be tested on a clean Windows profile.

#### Expected behavior

With the user's consent, register consistent Explorer / Open-with integration for `.md`, `.markdown`, `.mdown`, and `.mkd` while respecting existing Windows default-app choices. `.txt` should remain a separate opt-in policy decision.

#### Actual behavior before the fix

The application can open the supported formats, but the file association implementation only registers `.md`; other Markdown extensions are omitted from `Register()`.

#### Proposed action

Centralize Markdown association extensions, support all four in a consent-aware and Windows-compliant registration flow, audit refresh/unregister and installer behavior, and test clean installation, approve/decline, existing defaults, executable moves, and uninstall. Do not silently force Windows defaults.

#### Resolution and validation

The app registers the consented Markdown formats in Open with and Default Apps. Previous declines are preserved, and previous .md-only users can decline expansion. Registration tracks the executable path and schema version. The cleanup command removes the app’s entries and checks ownership of the legacy .md mapping.

The solution built with zero warnings and the isolated Windows registry regression checks passed for consent, migration, all four formats, .txt exclusion, path changes, preservation of another editor, and repeated cleanup. The packaged installer and interactive Explorer selection remain unverified. See [development procedures](DEVELOPMENT.md#windows-file-associations).

### IFR-002: Uninstalling an older copy removed the active handler

- Type and status: P2 bug, resolved in source.
- Affected area: Per-user uninstall cleanup after an executable move.
- Evidence and impact: Register copy A, launch copy B to update the shared handler, then run cleanup from A. Cleanup previously deleted B's handler, all four associations, and saved consent.
- Expected behavior: Only the current owner can remove a registered handler.
- Developer approval: “Yes, I approve registering and fixing both findings.”
- Action and resolution: Cleanup compares the invoking executable path with the registered owner under the same lock used for registration.
- Validation: The isolated Windows test verifies B's command, capabilities, four Open With entries, and consent survive cleanup from A. Cleanup from B still succeeds and can be repeated.

### IFR-003: Simultaneous first launches could record conflicting consent

- Type and status: P2 bug, resolved in source.
- Affected area: First-launch and legacy upgrade consent.
- Evidence and impact: Open two instances before answering either prompt. Accept the first and decline the second. Both previously read the undecided state, leaving registration enabled with a saved decline.
- Expected behavior: Concurrent launches share one decision and register only the approved formats.
- Developer approval: “Yes, I approve registering and fixing both findings.”
- Action and resolution: A per-user named mutex serializes reading consent, prompting, saving the answer, and updating registration. Waiting occurs on a worker thread.
- Validation: Two concurrent instances of the registration service share an isolated Windows registry subtree. With the first prompt held open, the second waits. Both acceptance and refusal produce one prompt and matching registration for every extension.

### IFR-004: Provider-neutral document translation

- Type and status: Feature, T1 offline core tested; T2 policy implemented and tested with mocked HTTP. Live Azure acceptance awaits region confirmation. T3 mock UI, variant switching, PDF export and separate Markdown Save As are implemented. T4 session and opt-in encrypted SQLite caching are implemented and mock-tested. Human accessibility and per-language visual qualification remain pending.
- Area and impact: Read-only document preview and derived translation variants.
- Evidence and expected behavior: The current viewer renders the original document. The approved plan calls for explicit translation of eligible content while preserving structure, source bytes and existing offline viewing.
- Developer approval: Approved the proposed T0 defaults, selected Azure F0 with region pending, and requested starting T1 with the fake provider.
- Action and validation: The host now binds batches to document sessions. Offline regression tests cover paragraph reconstruction, rejected markup, cancellation and late replies after opening another document. Historical integration and release gates are preserved in the [v1 plan](archive/translation-feature-implementation-v1.md).

- T5 feasibility: exact tokenizer and decoder parity on 100 cases. The current CPU candidate is deferred after the local latency gate. See the [benchmark evidence](archive/translation-feature-implementation-v1.md#t5--qualify-the-optional-offline-provider).

- Revised direction (2026-12-28): owner requested a fresh online API translation system with selective legacy reuse and requested the GitHub documentation update. This supersedes the active T0–T7 roadmap, not historical implementation records. MyMemory direct EN→FA smoke succeeded; v2 application implementation and live bilingual qualification are pending. Track AT0–AT7 in the [active plan](planning/translation-feature-implementation.md) and [design](design/TRANSLATION_SYSTEM_DESIGN.md). No code retirement or release approval implied.

- API v2 follow-up: MyMemory and optionally Ollama Cloud now run through the provider-neutral document session. The owner requested Ollama Cloud on `develop`, with mocked validation before any live qualification. [Implemented architecture](ARCHITECTURE.md#ollama-cloud-api-provider) · [Validation commands](DEVELOPMENT.md#translation-core-checks)

- Ollama Local follow-up. The owner requested a separate provider on `feature/ollama-local-translation` for English ↔ Persian using an installed model. The desktop build, mocked endpoint, model discovery, cancellation and cache-isolation checks, and the headless Edge preview and PDF fixture passed. Live Ollama verification remains pending. [Implemented architecture](ARCHITECTURE.md#ollama-local-api-provider) · [Validation commands](DEVELOPMENT.md#translation-core-checks)

### IFR-005: Unmatched offline demo text appeared translated

- Type and status: UI bug, resolved. Affected the desktop translation selector and document preview.
- Evidence: With English → Persian selected, the supplied screenshots show `hello this is test` labeled Translated, aligned right and available for Save As, despite zero changed segments.
- Expected behavior and impact: Keep the original text and reading direction when no sample matches. The prior presentation suggested a successful translation.
- Approval: The developer requested “fix this” after reviewing the proposed demo label and original-preview behavior.
- Resolution and validation: Labeled the provider as a sample-phrase demo. Zero-change demo results keep the original preview and explain the mismatch. TranslationCore and the bundled viewer regression exercise the reported sentence and supported sample phrases.

### IFR-006: Translated Markdown Save As could crash the application

- Type and area: desktop export bug, addressed. The developer reported a crash after selecting Save Markdown as. Inspection confirmed the WebView2 message callback opened a modal picker before returning, outside the save error handler. The precise exception on the reporting machine is unverified.
- Expected behavior: save a separate file or cancel and return to the current document. A picker or write failure should leave the viewer usable.
- Approval: the developer requested “yes fix it” after review of the proposed Save As change.
- Resolution: queue the picker on the WPF dispatcher, suppress duplicate requests, recheck the document and variant, and handle picker and file errors. Regression checks exercise deferred selection, save, cancel, and stale requests.

### IFR-007: Mixed technical prose was omitted from translation

- Type and status: Translation coverage bug, fixed in the API planner.
- Area: Shared Markdown and plain-text planning for Ollama Local, Ollama Cloud and MyMemory.
- Evidence and actual behavior: With the supplied `2026-12-05-ai-quantum-full.md` in Markdown mode, the compiled API planner selected two spans totaling 49 UTF-16 code units. The supplied Persian export changed exactly those two spans. Probes reproduced the omission when ordinary sentences contained an acronym, a number, a hyphen or curly quotes.
- Expected behavior and impact: Translate eligible prose around protected tokens while preserving document structure, numbers, identifiers and destinations. The old planner left most of the briefing in English.
- Approval and proposed action: The developer replied “fix it” after the evidence and proposed planner change were presented. Revise span planning and validation, then reproduce with the briefing and mocked providers.
- Resolution and validation: The planner now translates prose ranges around protected tokens and the preview labels its count as eligible segments. The original briefing now yields 73 ranges totaling 4,306 UTF-16 code units across all prose-bearing sections. Mock reconstruction passed structural validation and retained all 42 lines. The Ollama Local mixed-prose check verifies protected values and links across mocked HTTP and reconstruction.

## Entry template

Copy this template for each approved finding or feature. Use sequential IDs such
as `IFR-001`. Link to reproducible evidence and the approval message or review;
when no link is available, quote the approval with its date and context.

```markdown
### IFR-001: Title

- Type: Bug / Issue / Feature / Security / Technical debt / Improvement
- Priority: P0 / P1 / P2 / P3
- Status: Approved / In progress / Resolved / Deferred
- Affected area:
- Impact:
- Developer approval:

#### Evidence or reproduction steps

#### Expected behavior

#### Actual behavior

#### Proposed action

#### Resolution and validation
```
