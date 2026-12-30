# Curve Warp | Development roadmap

30 December 2026 · [Product requirements](prd.md#16-release-roadmap) · [Architecture](architecture.md) · [Glossary](../glossary.md)

Curve Warp Desktop and Curve Warp for Photoshop are supported products. They share the editor and engine. This roadmap orders engineering work. The PRD defines version targets and release criteria. A milestone can pass while a product still needs packaging or live validation.

## Current evidence

| Product | Verified today | Still open |
|---|---|---|
| Curve Warp Desktop | [Standalone editor](editor.md) and [self-contained x64 package](m7.md) with offline Windows Sandbox acceptance, local input, curve editing, session replay, full-resolution export, ICC display, RGB16, transparency and recovery trials | Windows 11 and wider display qualification |
| Curve Warp for Photoshop | [RGB8 capture](m6c1.md), [preview editing](m6c2.md), [native rollback](m6d1.md), [editor output diagnostics](m6d2.md), photographic Apply for [RGB8](m6d3.md) and [RGB16](m6d4.md), and [active layers, transparency and rollback](m6e.md) in CS6 x64 | Windows 11 and wider display qualification |

M6d.3 matched lossless Desktop output in a simulated host up to 45 MP. Live CS6 trials on four disposable RGB8 documents verified visual Apply, single-step Undo with exact pixel restoration and profile preservation. Both large photographs passed render cancellation and retry. Two additional live CS6 corrections matched Desktop across all 5,638,170 RGB samples on untagged and sRGB inputs.

## Planned sequence

| Milestone | Product focus | Evidence needed to finish |
|---|---|---|
| [M6d.3](m6d3.md) · Passed | Photoshop RGB8 photographic Apply | Matched live and Desktop output, ICC, unchanged regions, single Undo, cancellation, failure recovery and large-photo trials recorded |
| [M6d.4](m6d4.md) · Passed | Photoshop RGB16 | Live Apply matched Desktop after CS6 rounding. Exact Undo, ICC, zoom and 45 MP reopen verified |
| [M6e](m6e.md) · Passed | Photoshop active layer and transparency | Layer isolation, alpha, Undo, protected transparency rejection and halfway rollback verified. Masks and selections remain unsupported |
| [M7](m7.md) · Passed | Desktop as an independent application | Offline Windows x64 Sandbox launch, session replay, recovery and exact export verified without Photoshop, Adobe SDK or checkout |
| [M8](m8.md) · M8.3 installed | Shared interface and usability | Installed Desktop, offline Sandbox and live CS6 RGB8 and RGB16 layer tests passed. Shortcuts, inspection, Undo and discard verified. Physical 125% and 150% display checks remain open |
| [M9](m9.md) · Desktop M9.3.1 and filter M9.3.3 installed | Packaging and release | [Matrix](m9-matrix.md) records all 125 mandatory IDs covered within documented limits. M9.2 passed installed Desktop, live CS6 and offline Sandbox acceptance. [M9.3](m93.md) passed disposable upgrades, rollback and removal. [M9.3.1](m931.md) passed installed Desktop, live CS6 and offline Sandbox acceptance on .NET 10 LTS. [M9.3.2](m932.md) audited native components and distribution terms. [M9.3.3](m933.md) passed live RGB8 and RGB16 CS6 tests with the MSVC v143 filter. [M9.3.4](m934.md) prepared notices and source and verified CSparse replacement. [M9.3.5](m935.md) verified private recovery media. [M9.4](m94.md) passed on the personal Windows 10 workstation |

M7 builds on the existing Desktop editor. Its place in the sequence does not defer Desktop maintenance. Run the applicable Desktop regressions throughout M6. Keep Photoshop-specific restrictions local to the add-in.

## Release decisions

[Version 0.5 is accepted for personal use on the tested workstation](m94.md). [M9.3.5](m935.md) separates the final workstation checks from future distribution. Keep Windows 11, physical display coverage and ongoing servicing visible. Defer commercial publisher selection, signing and external release approval until distribution is proposed.

- **Desktop** follows FR-AUTO-008, FR-DESK-001 through FR-DESK-005 and the session requirements. Verify AC-026, AC-027 and AC-030 at their applicable release targets.
- **Photoshop** follows the host requirements. Verify AC-013, AC-019 and AC-029 in CS6 on disposable copies. Report simulated callback failures separately from live host evidence.
- **Both products** share correction, validation and image integrity requirements. For AC-028, use the same original samples, geometry, interpolation, anti-aliasing and profile. Compare decoded samples and ICC bytes. Exclude lossy JPEG from exact comparisons.

Keep the [PRD release table](prd.md#16-release-roadmap) authoritative for priorities. Record results in the corresponding milestone document and update this summary when the evidence changes.
