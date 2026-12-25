# Issue and feature register

Record newly discovered issues and bugs here after verification and explicit
developer approval, following [AGENTS.md](../AGENTS.md). Developer-approved feature
requests may also be tracked here. Historical findings remain in [the archive](archive/LEGACY_ISSUES.md).

## Entries

### IFR-001: Windows Explorer association is registered only for .md

- Type: Bug
- Priority: P2 (proposed)
- Status: Approved for tracking; fix not implemented
- Affected area: Windows Explorer file associations, first-launch registration, installer integration
- Impact: `.markdown`, `.mdown`, and `.mkd` are supported by the reader but do not receive equivalent Explorer association registration.
- Developer approval: User request in this conversation on 2026-12-25 to register the issue in project documentation and GitHub.
- GitHub issue: [#4](https://github.com/Arman-Sadeghi-2003/Markdown-reader/issues/4)
- Tracking branch: `refactor/documentation-v1`

#### Evidence or reproduction steps

1. `MarkdownReader/MainWindow.xaml.cs` explicitly accepts `.md`, `.markdown`, `.mdown`, `.mkd`, and `.txt` via `SupportedExtensions`; the Open File dialog also lists them.
2. `MarkdownReader/FileAssociation.cs` defines a single `Extension = ".md"`, and `Register()` creates a registry extension mapping for only that constant.
3. `MarkdownReader/App.xaml.cs` requests user consent before registration on first launch. The source does not prove that the installer overrides Windows defaults; actual Explorer behavior should be tested on a clean Windows profile.

#### Expected behavior

With the user's consent, register consistent Explorer / Open-with integration for `.md`, `.markdown`, `.mdown`, and `.mkd` while respecting existing Windows default-app choices. `.txt` should remain a separate opt-in policy decision.

#### Actual behavior

The application can open the supported formats, but the file association implementation only registers `.md`; other Markdown extensions are omitted from `Register()`.

#### Proposed action

Centralize Markdown association extensions, support all four in a consent-aware and Windows-compliant registration flow, audit refresh/unregister and installer behavior, and test clean installation, approve/decline, existing defaults, executable moves, and uninstall. Do not silently force Windows defaults.

#### Resolution and validation

Not fixed. Confirmed by source inspection; Windows installation / Explorer runtime behavior not yet tested.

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
