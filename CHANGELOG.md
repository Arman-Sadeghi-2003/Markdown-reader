# Changelog

This log uses the Windows app's assembly versions for the desktop milestones. Dates refer to the release version assignment or, for historical entries, the corresponding Git commits.

## Unreleased

- Revised the proposed translation design and implementation plan for a provider-driven multilingual MVP, retaining mandatory English/Persian quality gates and adding dynamic language discovery, pair validation and per-language release qualification. Updated README scope and planning link; no application code changed.

- Reviewed the translation design against 3.0.3.1 and added a phased implementation plan, release gates, and checklist linked from the README.

## 3.0.3.1 (2026-12-26)

- Updated the project, assembly, and file versions and the release documentation to 3.0.3.1.

- Fixed IFR-002 and IFR-003. Cleanup from an older executable now preserves the active copy's associations, and simultaneous first launches share one consent prompt. Added Windows regression coverage and documented ownership, consent coordination, and validation.

- Implemented IFR-001. Markdown Reader can now appear in Open with and Default Apps for all four Markdown extensions after consent. Upgrades preserve earlier choices. Added per-user uninstall cleanup, Windows registry regression checks, and updated the README, user guide, architecture, development procedures, and issue record.

- Registered approved finding IFR-001 for missing Windows Explorer associations for `.markdown`, `.mdown`, and `.mkd`, and linked GitHub issue #4. No application behavior changed.

- Consolidated documentation into architecture, user and development guides; relocated the proposed translation design and archived historical issues. Updated documentation references and agent instructions without changing application code.

- Reorganized all 35 historical issues in `docs/issue-bug.md` into five tables by type, keeping the priority table and its links intact.
- Documented proposals for document translation, brief generation, and text to speech in the project overview.
- Added a Windows download link and a sample document link near the top of the README.

## 3.0.3.0 (2026-12-14)

- Set the project, assembly, and file versions to 3.0.3.0 and updated the README and project overview to match.
- Added Ctrl+0 to reset the Mermaid diagram under the pointer to 1× zoom and the top-left without resetting page zoom. Updated the reset tooltip and diagram viewing documentation.
- Added arrow-key panning for the Mermaid diagram under the pointer, moving up to 50 pixels per key press with native key repeat. At scroll boundaries, normal page keyboard behavior applies; modified keys and editable controls are unaffected.
- Updated the Mermaid keyboard specification, viewing guide, and README to describe the implemented shortcuts.
- Added repository-wide agent instructions requiring current documentation, changelog entries for every change, and verification and developer approval before registering or fixing discovered issues.
- Added `docs/issue-feature-register.md` with an entry template for approved findings and features, preserving the historical issue log.

## 3.0.2.0 (2026-12-08)

- Fixed initial sizing for wide Mermaid diagrams. Narrow previews preserve a readable scale and allow scrolling and dragging.
- Added Ctrl+scroll zoom centered on the pointer inside each Mermaid diagram.
- Added wide and compact Mermaid diagrams and five colored priority-bar levels to the [sample document](markdown_test.md).

## 3.0.1.0 (2026-12-06)

- Added Compatibility and Plain text preview modes. Compatibility restores recognizable numbered headings and omits stray exported Mermaid styles while preserving adjacent labels. Plain text preserves source spacing and punctuation.
- Added segmented priority bars and milestone roadmaps for compatible flattened exports and explicit Markdown blocks.
- Added offline preview for document-relative images and a visible fallback for unavailable figures.
- Preserved document figures, priority bars, and milestone rows in PDF export. Added continuation headers to RTL tables and improved pagination for both text directions.
- Automatically select Compatibility view when a document has recognizable flattened-export formatting.
- Documented supported source formats and figure placement in the [document format guide](docs/USER_GUIDE.md).

## 2.0.0.0 (2026-11-17)

Desktop update recorded in commit `68627c5`.

### Added

- In-app link navigation with Back, Forward, and a return to the open document.
- Explorer integration for supported Markdown extensions and additional ways to open files, including drag and drop.
- Unicode BOM detection and fallback decoding for legacy text files.

### Changed

- Bundled the PDF export libraries for offline use and load them on demand.
- Updated WebView2 and reduced the web assets copied into the desktop build.

### Fixed

- Restored heading anchors for links within a document, including repeated headings.
- Improved automatic text direction detection and RTL table layout.
- Isolated malformed Mermaid diagrams and reset diagram controls between renders.
- Improved PDF handling for RTL content, lists, wide tables, and diagrams that need their own page.

## 1.3.1.0 (2026-08-20)

Initial desktop implementation recorded in commit `3d34914`, with follow-up fixes in `d783ed7`.

### Added

- A .NET 10 WPF application that hosts the Markdown viewer in WebView2.
- A bundled viewer with GitHub Flavored Markdown, manual and automatic text direction, Mermaid controls, and PDF export.
- Project and PDF export documentation.

### Fixed

- Sanitized rendered Markdown with DOMPurify before inserting it into the preview.
- Fixed the Auto direction control when no document is open.

## Earlier web viewer (2025-12 to 2026-05)

- Added the initial browser-based viewer in December 2025, followed by PDF export.
- Updated Mermaid support in January 2026 and added offline operation, a sample Markdown document, and theme changes in February 2026.
- Merged the web API implementation in May 2026 at the `Markdown` tag.

The `API_markdown` tag marks a separate web history snapshot from June 2026.
