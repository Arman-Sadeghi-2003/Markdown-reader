# Mermaid keyboard controls

Status: Ctrl+0 and arrow-key panning are implemented.

Keyboard shortcuts are available for Mermaid diagrams in the document preview. Shortcuts
apply to the diagram under the pointer while the reader window is active. The
user does not need to click or focus the diagram first.

## Shortcut behavior

| Shortcut | Action |
| --- | --- |
| Ctrl+0 | Reset the hovered diagram to its default zoom (1×) and return its viewport to the top-left, matching the existing Reset View button. |
| Up arrow | Scroll the diagram viewport upward by up to 50 pixels when content is available above. |
| Down arrow | Scroll the diagram viewport downward by up to 50 pixels when content is available below. |
| Left arrow | Scroll the diagram viewport left by up to 50 pixels when content is available to the left. |
| Right arrow | Scroll the diagram viewport right by up to 50 pixels when content is available to the right. |

Arrow directions describe movement through the diagram, consistent with the
existing pan buttons: Right reveals content farther to the right, and Down
reveals content farther below. Panning does not change zoom.

## Activation and boundaries

- Treat the whole Mermaid wrapper, including its viewport and controls, as the
  hover area, consistent with the existing Ctrl+scroll behavior.
- Affect only the diagram currently under the pointer. Moving to another diagram
  immediately changes the shortcut target; leaving all diagrams disables these
  shortcuts.
- Handle Ctrl+0 with Control pressed and no Alt, Shift, or Windows/Meta modifier.
  Handle arrow keys without modifiers, preserving modified keyboard shortcuts.
- Ignore shortcuts when the keyboard event originates in an input, textarea,
  select, or editable content.
- Consume Ctrl+0 over a diagram so WebView2 does not reset page zoom as well.
  Outside diagrams, preserve the normal page shortcut.
- Consume an arrow key only when the hovered diagram can move in that direction.
  At a boundary, or when the diagram fits without scrolling, preserve normal page
  keyboard behavior. Clamp movement to the available scroll range.
- Holding an arrow key uses normal keyboard repeat. Stop targeting a diagram when
  the pointer leaves it or the window loses focus; require a fresh pointer hover
  after focus returns.

## Implementation approach

`MarkdownReader/Web/js/mermaid-controls.js` tracks the hovered wrapper and routes
Ctrl+0 to the existing reset behavior and unmodified arrows to the pan behavior.
Hover listeners use the existing interaction
`AbortController` lifecycle so opening or rendering a document removes old hover
listeners and clears the target. Window blur also clears the target.

The shared pan function clamps each 50-pixel step to the viewport's scroll range
and reports whether it moved. Arrow keys cancel the page's default behavior only
after actual diagram movement. Holding a key uses native keyboard repeat.

The existing zoom buttons, pan buttons, dragging, and Ctrl+scroll remain available.
The Reset View tooltip describes Ctrl+0, and `docs/document-format.md` describes
both keyboard shortcuts.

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
