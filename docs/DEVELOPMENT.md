# Markdown Reader — Development

Application baseline: 4.0.0.0. Status: current implementation unless explicitly marked proposed.

## Build & run

```bash
dotnet build MarkdownReader/MarkdownReader.csproj
```

Requires the .NET 10 SDK (Windows) and the WebView2 runtime; the only NuGet dependency
is `Microsoft.Web.WebView2` (1.0.4129.50).

## Repository structure

The solution is `MarkdownReader.slnx`; the desktop project is `MarkdownReader/MarkdownReader.csproj`. WPF source and assets live in `MarkdownReader/`; bundled viewer, scripts, styles, fonts and libraries live in `MarkdownReader/Web/`. See [Architecture](ARCHITECTURE.md) for component ownership.

## Theming

`styles/variables.css` defines the "Luxury Light" palette — warm ivory background
(`#F7F2EA`) with a bronze accent (`#9C7A53`) — as CSS custom properties consumed by
the other stylesheets and by the WPF title bar. Change the values there to restyle
the viewer.

The app ships this one palette. A five-theme switcher carried over from the
browser-only build was removed as dead code — see
[docs/archive/LEGACY_ISSUES.md](archive/LEGACY_ISSUES.md) #25.

## Extending

- New styling → the matching file in `styles/`
- New rendering behavior → `js/markdown-renderer.js`
- New RTL script → add a pattern to `RTL_LANGUAGES` in `js/rtl-detection.js`
- New OS integration → the C# side (`MainWindow.xaml.cs`, `FileAssociation.cs`)

Keep the shell/web split intact: C# should stay responsible only for the window, file
access, and OS integration.

## PDF customization

**Filename** — near the end of `performPDFExport()`:

```javascript
const timestamp = new Date().toISOString().split('T')[0];
const filename = `markdown-export-${timestamp}.pdf`;
```

**Page size / orientation** — the `jsPDF` constructor options above.

**Margins and type scale** — the `margin`, `lineHeight` and `fontSize` constants at
the top of `performPDFExport()`.

**Raster quality** — the `rasterScale` constant in `performPDFExport()`.

**Fallback font** — `PERSIAN_FONT.fallback`.

## Diagnostics and regression testing

DevTools are available in Debug builds, disabled in Release. The tracked [sample Markdown](../markdown_test.md) supports manual smoke checks. Build from the repository root with `dotnet build MarkdownReader.slnx`. Use synthetic fixtures for startup and reopening, preview modes, relative figures and fallbacks, and multi-page LTR/RTL export with repeated table headers.

## Acceptance checks

1. Zoom and pan a diagram, hover it, and press Ctrl+0. Its zoom returns to 1× and
   its viewport returns to the top-left; page zoom stays unchanged.
2. Hover an overflowing diagram and press each arrow key. Available movement is
   up to 50 pixels per keydown, with no change to diagram zoom or page scroll.
3. Hold an arrow key. Movement repeats until the boundary is reached; no movement
   continues after release.
4. Test a diagram that fits, a diagram overflowing on only one axis, and all four
   scroll boundaries. Unavailable movement leaves page keyboard behavior intact.
5. Display two diagrams. Hover each in turn and verify only the hovered diagram
   responds, including when the pointer is over its controls.
6. Move the pointer outside every diagram. Ctrl+0 and arrows retain their normal
   page behavior. Repeat after switching away from and back to the reader window.
7. Verify modified arrows and shortcuts originating in editable controls are
   unaffected.
8. Re-render or open another document. Removed diagrams cannot receive shortcuts,
   and each key press affects the current diagram only once.
9. Verify the existing Reset View button, pan buttons, dragging, and Ctrl+scroll
   still work.

## Documentation and release governance

Follow [AGENTS.md](../AGENTS.md) for scope, context efficiency and approval rules. For changes, update only affected documentation and [CHANGELOG.md](../CHANGELOG.md) under Unreleased. Read-only investigations do not require edits. Record newly verified issues only after explicit developer approval in [the register](ISSUE_FEATURE_REGISTER.md). The repository is licensed under [AGPL-3.0](../LICENSE). Use the targeted automated checks described below; installer sources remain outside this repository.

## Windows file associations

Run `dotnet run --project tests/Associations/Associations.csproj` on Windows. The suite covers uninstalling an older copy after a move and two concurrent startup requests with both possible consent answers. The test exercises the registration code under a unique temporary HKCU subtree and removes it afterward.

For release validation, use a disposable Windows profile. Set another editor as the default for `.md`, accept registration, and open a file of each Markdown type through Explorer. Select Markdown Reader as the default for `.mkd` alone and verify double-click behavior for both extensions. Repeat with a declined prompt and with a previous version that had registered `.md`.

Installer sources are outside this repository. A per-user uninstaller should run `MarkdownReader.exe --unregister-file-associations` as the registering user before deleting the executable, wait for exit code zero, and verify Explorer cleanup. When another executable owns the registration, cleanup exits successfully and preserves that copy's associations. Installation should leave registration to the application's consent flow.

## Translation core checks

Build the desktop app with `dotnet build MarkdownReader/MarkdownReader.csproj`. Use `dotnet run --project tests/TranslationCore -- --ollama-cloud` for mocked Ollama Cloud requests in both directions, consent, token limits, authentication and quota errors, cancellation, reply validation, scoped cache reuse and Markdown Save As. Use the same test project with `--mymemory`, `--mymemory-pipeline` and `--mymemory-cache` for MyMemory regressions.

Run `dotnet run --project tests/TranslationCore -- --ollama-local` for mocked catalog discovery, manual model verification, both directions, redirects, cancellation, request timeouts, reply validation and cache separation. Live qualification still needs a running Ollama server, installed model, both directions on synthetic technical text, cold-start timing and confirmation of offline inference.

The Ollama Local fixture also exercises mixed prose with protected technical tokens, common punctuation and link labels. The MyMemory pipeline and cache fixtures verify protected source spans and validation of reused results.

Run `dotnet run --project tests/TranslationCore -- --translation-settings` to check the desktop provider list, provider-specific controls, offline preview consent and deferred Save As.

Build `tests/TranslationCore/TranslationCore.csproj` before running `node tests/TranslationCore/viewer-export.cjs --ollama-local --export`. Use `--ollama-cloud` for the cloud fixture. These checks use Node 22 and Edge to switch previews and download both PDF variants in a temporary headless profile. Set `EDGE_PATH` for a non-default Edge installation.

Ollama Cloud live qualification requires explicitly authorized synthetic requests on the intended network and account. Verify the selected model's response and usage fields, payment and throttling behavior, latency and bilingual technical quality in both directions. Keep credentials, document content and raw responses out of logs. [API translation v2 qualification](planning/translation-feature-implementation.md#at7--qualification-and-migration)

The suite also exercises opt-in persistent reuse in temporary SQLite databases, expiry with an injected clock, ciphertext and database corruption, and clearing. It uses Windows system SQLite through SQLitePCLRaw. The translation suite verifies session cache hits against HTTP counters and quota reservations, partial-miss consent estimates, credential rotation and disabled-cache bypass. It includes synthetic Azure HTTP checks using an in-memory handler and a dummy credential. No Translator account is required. Run on Windows for the DPAPI checks. The policy suite uses temporary credential and ledger files, exercises both language directions, and simulates quota exhaustion, 429, authentication failure, cancellation and ambiguous timeouts.

Run `dotnet run --project tests/TranslationCore/TranslationCore.csproj` to validate provider direction filtering, reply correlation, ordering and cancellation with the offline fake. The suite also covers Markdown and plain-text reconstruction, catalog expiry and discovery failure, document reload and departure, delayed replies, and source-file integrity. Run the separate T0 renderer probe for bundled Marked fixture parity.

## Offline model feasibility (historical; deferred)

Native inference is outside the API-first MVP. The following procedure is preserved for reproducing prior evidence, not required for v2 development.

See the [isolated CPU parity procedure](../tests/OfflineParity/README.md) for asset revisions, reference generation and validation commands.
