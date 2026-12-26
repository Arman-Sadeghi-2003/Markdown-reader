# Markdown Reader — Development

Application baseline: 3.0.3.1. Status: current implementation unless explicitly marked proposed.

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

## Customizing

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

Follow [AGENTS.md](../AGENTS.md); update affected documentation and [CHANGELOG.md](../CHANGELOG.md) under Unreleased. Record newly verified issues only after explicit developer approval in [the register](ISSUE_FEATURE_REGISTER.md). The repository is licensed under [AGPL-3.0](../LICENSE). Automated test infrastructure and additional packaging procedures are not established by this document.

## Windows file associations

Run `dotnet run --project tests/Associations/Associations.csproj` on Windows. The suite covers uninstalling an older copy after a move and two concurrent startup requests with both possible consent answers. The test exercises the registration code under a unique temporary HKCU subtree and removes it afterward.

For release validation, use a disposable Windows profile. Set another editor as the default for `.md`, accept registration, and open a file of each Markdown type through Explorer. Select Markdown Reader as the default for `.mkd` alone and verify double-click behavior for both extensions. Repeat with a declined prompt and with a previous version that had registered `.md`.

Installer sources are outside this repository. A per-user uninstaller should run `MarkdownReader.exe --unregister-file-associations` as the registering user before deleting the executable, wait for exit code zero, and verify Explorer cleanup. When another executable owns the registration, cleanup exits successfully and preserves that copy's associations. Installation should leave registration to the application's consent flow.
