# Curve Warp | Development roadmap

23 December 2026 · [Product requirements](prd.md#16-release-roadmap) · [Architecture](architecture.md) · [Glossary](../glossary.md)

Curve Warp Desktop and Curve Warp for Photoshop are supported products. They share the editor and engine. This roadmap orders engineering work. The PRD defines version targets and release criteria. A milestone can pass while a product still needs packaging or live validation.

## Current evidence

| Product | Verified today | Still open |
|---|---|---|
| Curve Warp Desktop | [Standalone editor](editor.md) with local file input, curve editing, session replay, full-resolution export, ICC display, RGB16 and transparency trials | Independent packaging, clean-machine acceptance without Adobe software, installation lifecycle and user documentation |
| Curve Warp for Photoshop | [RGB8 capture](m6c1.md), [preview editing](m6c2.md), [native rollback](m6d1.md), [editor output diagnostics](m6d2.md) and [photographic Apply](m6d3.md) in CS6 x64 | RGB16 editing and output, active layers and transparency |

M6d.3 matched lossless Desktop output in a simulated host up to 45 MP. Live CS6 trials on four disposable RGB8 documents verified visual Apply, single-step Undo with exact pixel restoration and profile preservation. Both large photographs passed render cancellation and retry. Two additional live CS6 corrections matched Desktop across all 5,638,170 RGB samples on untagged and sRGB inputs.

## Planned sequence

| Milestone | Product focus | Evidence needed to finish |
|---|---|---|
| [M6d.3](m6d3.md) · Passed | Photoshop RGB8 photographic Apply | Matched live and Desktop output, ICC, unchanged regions, single Undo, cancellation, failure recovery and large-photo trials recorded |
| M6d.4 | Photoshop RGB16 | Validate native-depth capture, preview and corrected output against Photoshop round-trip controls. Account for CS6 rounding separately from Desktop file precision |
| M6e | Photoshop active layer and transparency | Verify targeted layer changes, alpha and untouched layers. Confirm rollback and document unsupported masks and selections |
| M7 | Desktop as an independent application | On a Windows x64 machine without Photoshop, Adobe SDK or checkout, run the complete Desktop workflow offline. Open a file, edit, save and reopen a session, export, cancel and retry. Document supported formats, runtime prerequisites and limitations |
| M8 | Shared interface and usability | Check common tools, shortcuts, inspection and history in both products. Distinguish saving edits, exporting files and applying to the active document |
| M9 | Packaging and release | Verify independent installation, upgrade, coexistence and removal. Preserve user files and the other product. Record compatibility, licensing, regression and recovery results for each package |

M7 builds on the existing Desktop editor. Its place in the sequence does not defer Desktop maintenance. Run the applicable Desktop regressions throughout M6. Keep Photoshop-specific restrictions local to the add-in.

## Release decisions

- **Desktop** follows FR-AUTO-008, FR-DESK-001 through FR-DESK-005 and the session requirements. Verify AC-026, AC-027 and AC-030 at their applicable release targets.
- **Photoshop** follows the host requirements. Verify AC-013, AC-019 and AC-029 in CS6 on disposable copies. Report simulated callback failures separately from live host evidence.
- **Both products** share correction, validation and image integrity requirements. For AC-028, use the same original samples, geometry, interpolation, anti-aliasing and profile. Compare decoded samples and ICC bytes. Exclude lossy JPEG from exact comparisons.

Keep the [PRD release table](prd.md#16-release-roadmap) authoritative for priorities. Record results in the corresponding milestone document and update this summary when the evidence changes.
