# Standalone editor experiment · 14 December 2026

## v0.1 exit review before implementation

The [roadmap](prd.md#16-release-roadmap) feasibility evidence is sufficient to start standalone work. Formal release sign-off remains open.

- [PoC A](poc-a.md) covers FR-HOST-001–004 and 013 on flat unselected RGB8/16 backgrounds. Eight exported comparisons with zero differing samples cover immediate Undo, identity, native inversion and dialog Cancel. The native callback harness returns errors after partial transfer. Only CS6 can confirm rollback. NFR-REL-002 and mid-transfer FR-HOST-013 remain release risks. On disposable copies interrupt after output tiles, inject a callback failure separately, then compare samples, history and modified state. No host changes in this increment.
- [PoC B](poc-b.md) covers FR-HOST-014, FR-AUTO-001/002, NFR-QUAL-001/013 and NFR-REL-001/008. Horizon and joint horizontal/vertical maximum intermediate errors were 0.00589 and 0.00480 px. Invalid numbers, conflicts and folds were rejected. Separate nearest diagnostics and bilinear RGB8 rendering use original pixels.
- [Binding history](binding-history.md) supersedes the staged cubic approach. Four matched histories agreed exactly. The six-stage forward trial measured 2.92 ms median cached update, 12.84 ms render and 81.4 MiB peak on 512². [Shape](shape-preservation.md) and [cue](photographic-cues.md) results justify keeping fixed source bending without automatic assumptions. Process separation addresses NFR-REL-011 at design level. Crash recovery remains untested.
- Offline local proofs need no account, telemetry, services or photo upload (NFR-SEC-001–008). Session import validation (009/010) becomes applicable with persistence. Distribution review, IPC, RGB16 deformation, alpha, ICC, final sampling, full-resolution throughput and remaining MVP commands are separate gates.

## Increment plan

1. Exercise arbitrary photo extents, double-precision viewport and cubic edits headlessly. Keep coordinates in original pixels. Scale only the preview raster.
2. Wrap the fixed-domain solver in serial provisional edits. Publish validated map, target and pixels together by revision. Establish conforming protection before moving bindings. Bind subsequent features against the accepted preview.
3. Use the installed Windows Desktop runtime for a WPF file adapter, canvas and commands. Measure the integrated path and assess practical limitations before adding a graphics dependency.

## Try the editor

Use the [local restore and Release build](poc-b.md#reproduce-on-windows-x64) from the repository root. Run these commands separately.

```powershell
.\managed\Desktop\bin\Release\net9.0-windows\CurveWarp.Desktop.exe
python benchmarks/editor_trial.py
```

1. Open an opaque RGB8 JPEG, PNG or BMP. The editor starts in Draw. Wheel zooms around the pointer. Middle-drag or Space-drag pans. F fits. 100% uses the original pixel scale, even when the available detail is lower.
2. Click two or more distinct anchors. Leave room between moving endpoints and the fixed perimeter. Press Enter. Drag the round handles to trace a bow and the square anchors to reposition joins. Shift mirrors an opposite handle. Ctrl-drag a control to translate the trace. Esc discards an unfinished trace.
3. For stationary geometry choose **Protect feature** before binding any moving curves. Green denotes protection. Press P to draw again. Protection contributes zero displacement in original coordinates. A later binding on a warped preview instead holds the feature at its current destination.
4. Choose **Bind curve**. The photograph stays unchanged. Drag a target control or use Best fit, Horizontal or Vertical. Hold O to inspect the original, Ctrl+H to hide overlays. Draw and bind further curves on the accepted preview. Select earlier curves in the list.
5. A rejected target appears red over the last accepted pixels. Adjust it or press Esc. Esc during a drag restores its starting frame. Ctrl+Z undoes one binding, protection or completed target edit. Undoing a binding returns to the editable trace. Opening another image or closing loses session state. No export or Photoshop operations.

## Implementation and limits

- [Editing](../managed/Editing) depends on Engine alone. The [desktop](../managed/Desktop) owns file decoding, input, command routing, display and hit testing. WPF draws a single surface with high-quality bitmap scaling and constant-size controls in device-independent units. Double-precision positions remain in original pixel coordinates. Zoom, selection, comparison and tracing never call the solver (FR-UI-001–003/032/033/035–037/042, FR-VIS-002/009/011).
- FR-CURVE-001–003/013/014/019/021, FR-STR-001/004/005, FR-TRANS-001/007. Initial straight cubics have handles at thirds. Joined endpoints move together. Straightening projects all controls onto the centroid line. Estimate arc-length moments by subdivision until control polygon excess is at most 1e-6 px per piece or depth 18. Use the major covariance axis for Best fit. Check the quadratic projected derivative and reject reversal or collapse. Fixed borders can preclude the requested line. Two-reference fit, anchor insertion/removal and persistent tangent types remain open.
- FR-BIND-001/002/010, FR-PROT-001/003, FR-DEF-019–024/026/028/030/037/038. Conforming meshes now permit clipped last cells. The editor uses the next odd integer at or above the long side divided by 100 to bound grid size and avoid implicit spacing halving. Require at least two cells per dimension. Guards define the domain before moving binding. Adding protection after correction would need a verified domain transition. Moving edits share a fixed original-coordinate system and cached reduced Cholesky factor. The existing 0.05 original px continuous moving budget and 0.002 px curved protection budget remain in force. Straight guard chords are stationary to numerical tolerance. Sharp, clustered, near-border or large-scale edits may be rejected. No automatic relaxation or cues.
- NFR-PERF-012, NFR-QUAL-001/003/014/019. Keep the encoded file snapshot and one immutable RGB8 preview, longest side up to 1024. The WPF decoder ignores profiles. EXIF orientation is unhandled. Reject unsupported pixel formats and multiple frames. Render by scaling both triangles into raster coordinates, then bilinearly sampling encoded RGB once from that preview. Never sample a previous correction. No RGB16, transparency, color-managed display, full-resolution detail tiles or final renderer.
- The UI captures a provisional path. One worker runs at a time per editor. Session forks copy mutable binding records, share frozen correspondences and reuse factors serially. During a solve the newest pointer path replaces the waiting draft. Skip obsolete drag results and submit the newest path. Release issues a new revision immediately. Supersession cancels pending work and checks the revision again on the dispatcher before publishing pixels and geometry. Individual factorizations, decode and bitmap creation remain noninterruptible. Fast continuous motion may show only the overlay until the pointer pauses. One previous frame is retained for Undo. Full history, memory budgets and sustained latency need further work.

## Verification · 14 December 2026

Windows build 26300 x64, SDK 9.0.321, Windows Desktop 9.0.23, local CSparse 4.4.1 matching the PoC B hash. Python 3.11.3, NumPy 1.23.5, SciPy 1.13.0. SDK 10 absent. No SkiaSharp in the project cache. WPF alone built without additional packages. Release build passed with zero warnings. No Photoshop invocation.

[Editor checks](../managed/EditorTests/Program.cs) and [photo driver](../benchmarks/editor_trial.py) write to a fresh ignored build/editor-* directory. Review preview.png for the offscreen WPF layout and comparison.png for distorted, corrected and clean images.

| Trial | Observed |
|---|---|
| 641 × 479 domain, 321 × 240 raster | Independent inverse samples agreed within half a channel level. 1,001 stationary probes within 1e-7 px. Preview bind retained the map and all bytes. Conflict and fold rejected. |
| 512² local astronaut, known distortion, two absolute eight-part targets and straight guard | SSIM .61740 → .97839, PSNR 16.88 → 33.58 dB, MAE 16.407 → 1.845. Continuous bound .049906 px. Reversing target edits and returning after repeated edits reproduced pixels. |
| Same photo, CPU, warmed process | Decode 30.8 ms, first two edits together 152.6 ms. 21 cached updates including bitmap creation median 14.26 ms, p95 16.60 ms. One preparation. |
| 1537 × 1023 resized JPEG, 1024 × 682 preview | First WPF Best fit command 106.0 ms through dispatcher publication. Offscreen 1100 × 720 layout. Whole test process peak working set 183.2 MiB including earlier fixtures. |

Also passed viewport, control continuity, cancellation, stale completion, failed draft retention, undo and exact encoded snapshot checks. Re-ran continuous and Bézier managed tests, photo_trial.py and binding_history.py including SciPy verification. These timings exclude monitor presentation. The photo recovery trial supplies known targets. The JPEG checks UI commands and scaling. Neither establishes perceived smoothness or photographic usefulness on manually traced horizons. Next test real landscapes and buildings at several DPI settings, sustained dragging, sharp joins, larger originals and limited memory before changing solver or rendering defaults.
