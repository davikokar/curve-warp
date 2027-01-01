# Standalone editor experiment · 14 December 2026

## Drawing panel · Desktop and Photoshop

The left panel highlights the active tool in blue. Hover over an icon for its name and action (FR-UI-003/031, FR-BIND-001, FR-PROT-001).

| Tool | Behaviour |
| --- | --- |
| Draw line · diagonal line | Start with P or Ctrl+P. Finishing binds the trace as a movable curve. |
| Draw protection · line with lock | Finishing protects the trace at its current position. |
| Select · arrow | The default on opening a photo and after finishing. Select curves and edit their controls. |

Switch between drawing tools without losing anchors. To refine a trace before binding, choose **Select** after placing at least two points. Drag the round handles to shape the curve, then click the cyan broken link on the **Unbound** draft row to bind. Click the open lock to protect it. With only one point, Select discards it. Undo immediately after automatic binding or protection also returns to the unbound trace.

Desktop session files retain unfinished anchors. The drawing tool is transient. Reopened unfinished polylines start in Draw line, so choose Draw protection before finishing a protection trace.

## View panel · Desktop and Photoshop

Click **ICC on** or **ICC off** beside the View heading to toggle display color management. Hover for profile details or warnings. This affects only the display. In read-only Photoshop inspection, the ICC button stays in the top bar (NFR-QUAL-008/021).

The four icons below Drawing have tooltips. Blue marks active settings. View changes leave the correction and Undo history intact (FR-UI-003/031, FR-VIS-001/004/009/011).

| Icon | Action |
| --- | --- |
| Dashed curve · Sources | Show or hide the original positions of visible curves. |
| Grid | Show or hide the deformation grid. |
| Stacked layers · Overlays | Toggle all overlays with the button or Ctrl+H. Restoring overlays preserves the Sources and Grid settings. |
| Photo · Original | Hold the button, O or Ctrl+B to see the original photo without overlays. Release to return to the current view. |

## Zoom panel · Desktop and Photoshop

The Zoom heading shows the current percentage when a photo is open (FR-UI-008). The icons below View change the viewport without changing the correction. Hover for the command and shortcut (FR-UI-003/031–034).

| Icon | Action | Shortcut |
| --- | --- | --- |
| Frame · Fit | Fit the whole photo to the window. | F or Ctrl+F |
| Magnifier with 1:1 · 100% | Show one image pixel per screen pixel. | Ctrl+1 |
| Magnifier with a curve · Zoom to curve | Frame the selected visible curve or draft, including its handles. | Ctrl+2 |

Zoom to curve stays disabled until there is a visible curve to frame. A draft needs at least two points. In read-only Photoshop inspection, the zoom percentage, Fit and 100% appear in the header because the editing sidebar is hidden.

## Image Quality panel · Desktop and Photoshop

Below Straighten, **Anti-alias** reduces moiré in compressed areas. **Interpolation** selects the sampling method. Both affect the full-resolution view at 100% and above, Desktop full-resolution export and Photoshop Apply (NFR-QUAL-018/019). The fast preview stays bilinear.

With another interpolation selected, hold **Hold for bicubic** or Ctrl+I on a corrected full-resolution view to compare with bicubic using the same anti-alias setting. Release to return to the selected method.

## Edit panel · Desktop and Photoshop

Below Zoom, the left curved arrow undoes the last edit (Ctrl+Z) and the right curved arrow redoes it (Ctrl+Y). During drawing, the arrows step through anchors. Hover over either icon for the current action and shortcut. Unavailable actions are dimmed (FR-UI-003/031, FR-HIST-001/002).

## M9.2 installed in Desktop and Photoshop · Undo and error recovery

In Desktop and the Photoshop editor, Ctrl+Z and Ctrl+Y step through interpolation and anti-aliasing changes in the same order as curve edits. Each setting change takes one step. Inspect at 100% or above to see the sampling difference. The fast preview stays bilinear. Changing the zoom, holding a comparison shortcut or hiding overlays does not add a step.

While drawing, Undo follows anchors and settings in order. Finishing groups the trace into one command. Cancelling the trace leaves applied sampling choices available to undo. Loading an editable session restores its settings with an empty history. Returning to the saved correction and settings clears Desktop’s unsaved marker. After Apply, Photoshop manages its own History.

If a target is rejected, check the curve numbers in the status message. At a shared point both targets must agree. Keep fixed edges in place and reduce bends where the image would fold. Esc clears the rejected edit. If memory is insufficient, close other applications and retry. If the Photoshop connection is lost, check the document in Photoshop and reopen the filter. A new filter session cannot recover unsent edits.

## M9.1 installed · Radius, editable sessions and JPEG export

In either editor, press Enter or **Set** to commit a typed radius. Press Esc to revert. Until resolved, the radius stays on its curve. Changing selection, dragging, drawing, hiding, resetting, undoing correction history and sending output are blocked. You can still inspect the image. Explicitly discarding work remains available.

Desktop shows **Save soon…** when the editable session approaches a storage limit. Save your current session. Saving does not reset its replay history. Repeated changes to anchor modes alone are compacted. If a new edit cannot fit, the editor keeps the accepted correction and explains the limit. You can still save the accepted work, undo, or simplify an unfinished trace.

Desktop asks before writing any JPEG, including when the typed extension overrides the selected filter. JPEG is lossy RGB8. The prompt also describes any white background or reduction from 16 bits. Choose **No** to keep editing without creating a file. Use PNG for lossless output or TIFF when offered.

## M8.3 · Keyboard and inspection

Press **F1** or choose **Shortcuts** below Image Quality. F1 or Esc closes the reference. The Photoshop editor omits the Desktop file commands.

| Action | Shortcut |
| --- | --- |
| Fit, actual pixels, zoom to the selected curve or draft | F or Ctrl+F, Ctrl+1, Ctrl+2 |
| Pan while drawing | Drag with the right mouse button |
| Constrain the next segment to 45° increments | Hold Shift while drawing |
| Hold for the original, toggle overlays | O or Ctrl+B, Ctrl+H |
| Hold for bicubic comparison | Ctrl+I with another interpolation selected and a corrected full-resolution view |
| Start a Bézier trace, finish, cancel, delete | P or Ctrl+P, Enter, Esc, Delete |
| Remove the last point while drawing | Backspace |
| Undo and redo | Ctrl+Z, Ctrl+Y |
| Desktop only · open photo, open session, save session | Ctrl+O, Ctrl+Shift+O, Ctrl+S |

Hold **Shift** while drawing or extending either end of a curve to snap the guide to the nearest horizontal, vertical or diagonal direction (FR-CURVE-020). Click with Shift held to place the point at the end of the guide. A diagonal stops at the photo edge. Release Shift to draw freely.

Hover over the last square to see a check mark beside the crosshair when clicking will finish the line. Press **Backspace** once per point to step back while drawing, even with Shift held (FR-CURVE-001, FR-HIST-001). The guide follows the previous point. Removing the first point leaves Draw active. After **Continue drawing**, Backspace can also trim the original curve from the chosen end. Ctrl+Z restores a removed point. Esc cancels the extension and restores the entire original curve.

The radius box accepts **Full**. Enter commits the value and Esc restores the previous value. While typing, Undo and Redo edit the text. Confirm or revert a pending radius before using correction history. Drawing history steps through anchors. After finishing, a whole drag counts as one edit. Panning, comparisons and zoom leave history intact.

**Fast preview** appears at reduced scale or during an edit. At 100% or above, let **Refining…** finish before judging pixels. **Full resolution** uses the visible region from the original with the final sampling settings shown in its tooltip. Holding a comparison temporarily replaces that view. If inspection fails, hover over **Preview only** for details and click the **1:1** magnifier to retry. In Photoshop, hover over disabled **Apply** for guidance.

## File panel · Desktop

Drag one photo (JPEG, PNG, BMP or TIFF) or saved **.curvewarp** session from File Explorer onto the central canvas (FR-DESK-001/002). The canvas highlights for supported extensions. Dropping a file follows **Open photo** or **Open session**, including the prompt for unsaved work. A session reuses the open photo if it matches. Otherwise, Desktop checks for the original under its saved filename in the same folder as the session. If you move both files together, keep the photo name unchanged. If the photo is missing, unreadable or different, choose the unchanged original when prompted. Cancelling or failing to open the file keeps the current session. Photoshop receives its image from the host.

The File panel above Drawing groups **Open photo**, **Open session**, **Save session**, **Close photo**, **Export preview PNG**, **Export full resolution** and **About** (FR-DESK-001 through FR-DESK-004). During file operations, the cancellation button appears in the footer. Right-click the Curves heading for **Reset all**. The Photoshop editor groups **Discard and return**, **Apply** and **About** at the bottom left (FR-UI-009).

Choose **About** to see the product name, version and build number. Press Enter or Esc to close the dialog and return to your work.

## M8.2 candidate · Closing, saving and exporting

The bottom right shows the image format, filename, original dimensions and preview dimensions. Hover to read the complete text if the name is long.

Desktop marks unsaved work with an asterisk in the title. Save session keeps editable curves, unfinished traces and sampling settings. **Export preview PNG** writes the interactive RGB8 or RGBA8 raster without overlays or an embedded ICC profile. The suggested name replaces the photo extension with `-preview.png`, so `summer.trip.jpg` becomes `summer.trip-preview.png`. The tooltip and save dialog show the dimensions. **Export full resolution** renders at original dimensions. It selects the original format for JPEG, PNG and supported TIFF photos. BMP defaults to lossless PNG. Choose another format in the dialog or type a supported extension to override the default. Both export dialogs start in the original photo's folder, even when the session is stored elsewhere. You can choose another folder for each export (FR-DESK-003/004). Neither image command clears the asterisk.

If the chosen export already exists, check the full path and choose **Yes** to replace it or **No** to return to file selection. Both commands protect the open source photo. The existing image stays in place until the new output is ready. Cancellation or failure keeps your edits and the previous export.

Opening another photo or session, closing the photo and closing the window offer the same choices when work is unsaved. **Save** continues only after verification succeeds. **Discard** continues without saving. **Cancel** or Esc keeps the current work. If Save is unavailable, cancel the prompt and finish, revert or correct the pending edit. During a save, export or render, use the cancellation button or Esc before closing.

In Photoshop the title identifies the active target. **Apply** submits the full-resolution correction. **Discard and return** exits immediately without writing. The window close button asks before discarding edits. The prompt offers no file commands.

The Straighten panel stays below Curves, with all four commands in one row. Hover over a shortened status message to see the full text.

## M8.1 · Saving a correction

Desktop now saves interpolation and anti-aliasing with the correction. Reopening a version 2 session restores both settings. Keep the original photo. Older version 1 files lack those choices, so the editor announces that it selected Catmull–Rom with anti-aliasing on. Check the settings before exporting. **Save to a new name** to keep the earlier file usable in M7, which cannot read version 2.

In either editor, press Enter or click Set to accept a typed radius. Press Esc in the radius box to restore the last accepted value. Until then Desktop disables Save session, Apply preview and Export full resolution. Photoshop disables Apply. After reverting or accepting, all other eligibility checks still apply. Desktop can export an unchanged photo. Photoshop needs a deformation.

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

1. Open an opaque RGB8 JPEG, PNG or BMP, an opaque RGB16 PNG or TIFF, or a straight RGBA8/16 PNG or TIFF. The editor starts in Select. Wheel zooms around the pointer. Right-drag the background to pan at any zoom. Ctrl+F fits. Ctrl+1 shows actual pixels.
2. Choose **Draw line** or **Draw protection**. Click to place anchors. The dashed guide shows the next segment. After placing two or more points, click the last square again to finish without adding another point (FR-CURVE-001). This also works when extending either end. You can also double-click the final point or press Enter. Leave room between moving endpoints and the fixed perimeter. Esc cancels an unfinished trace.
3. Protection keeps a feature where it appears now, even after earlier deformations. Green marks protected lines. Select a bound curve in the list to resume editing.
4. Binding leaves the photograph unchanged. Drag the selected gold line between controls to translate the entire target. Drag squares or circles to reshape it, or use Best fit, Horizontal or Vertical. Press and hold the original comparison button or Ctrl+B to view the uncorrected photo without overlays. Release to return. Before the first correction only the overlays change. **Overlays** (Ctrl+H) shows or hides the curves while preserving the correction. Draw further curves on the accepted preview. Select earlier curves in the list.
5. Larger bends are supported automatically. A gold **Approximate** label shows the continuous error bound in original pixels when a bend needs the wider preview tolerance.
6. A rejected target appears red over the last accepted pixels. Adjust it or press Esc. Esc during a drag restores its starting frame. Use **Undo** (Ctrl+Z) and **Redo** (Ctrl+Y) to step through up to 50 completed operations. Undoing a binding returns to the editable trace. Save the session before switching photos or closing. Use **Apply preview…** for a PNG. Photoshop integration remains separate.

### Large-image export · v0.5-M5d · 18 December 2026

Launch `managed/Desktop/bin/Large/Release/net9.0-windows/CurveWarp.Desktop.exe`. To rebuild this copy append `-p:BaseOutputPath=bin/Large/` to the Release command. The previous ICC build remains under `bin/Color`.

1. Open a disposable large RGB16 or RGBA16 TIFF or PNG. Make a bend and press Ctrl+1. Pan across detailed edges and compare the original and bicubic views. Wait for **Full resolution** to let export reuse the native source decode.
2. Choose **Export full resolution**. Try Esc during rendering, then retry with the same unused filename. Confirm that cancellation leaves the edit intact. Save again under a different name while still at 100%.
3. Compare lossless results at 100% with the same ICC settings. Check the edges, opacity and detail across the whole image. JPEG still requires confirmation for depth or transparency loss and uses quality 100.

[Strip rendering](algorithms.md#strip-rendering--m5d) limits the native output buffer to 256 rows and normally 16 MiB. The editor keeps the original file and a full native decode for random access. JPEG also needs an RGB8 frame and Windows encoder memory. The [preflight and verification checks](architecture.md#large-image-export-m5d) account for these differences. File size, compressed PNG bytes and TIFF layout can change. Lossless sample values and supported profiles must agree. Native codec calls and disk flushes can delay cancellation. Allow enough free space for the entire new output, including when replacing a file.

#### M5d verification

Run `python benchmarks/large_images.py` after a normal build or set `$env:CURVE_WARP_OUTPUT="Large"` for the isolated build. It uses the existing Python imaging tools, needs several GiB of temporary space and compares against M5c.3 when the Color test binary exists. Each process measures its own peak working set including input bytes, decode, inspection, WPF and codec overhead. Timings include final geometry validation through publication. The uncached tests deliberately decode again after a 1920 × 1080 inspection. The cached tests reuse a completed native decode after cancellation and an injected failure.

One Windows x64 run on the i7-9700 with .NET 9, CPU rendering, one bend, default adaptive Catmull–Rom and an 8192 × 5464 photograph with embedded sRGB gave these results.

| Native TIFF | M5c.3 uncached | M5d uncached | M5d first cached export |
|---|---:|---:|---:|
| RGB16 | 1,524 MiB / 1.82 s | 1,160 MiB / 2.13 s | 905 MiB / 1.80 s |
| RGBA16 | 1,949 MiB / 2.50 s | 1,419 MiB / 3.05 s | 1,091 MiB / 2.68 s |

Peak memory fell in both cases. Uncached TIFF export was slower in this run. Timings depend on scheduling and disk activity. A separate RGB16 PNG run measured 1,062 MiB and 7.60 s compared with 1,425 MiB and 9.46 s in the earlier Color trial. These measurements cover a single bend and do not establish the ten-curve target or Photoshop memory consumption.

All 45 MP TIFF samples matched across both builds, repeat saves and inspection crops. Checks also covered source immutability, ICC bytes, TIFF resolution and strip sizes, JPEG quantization, cancellation, simulated memory pressure, failure during output, retry and destination races. The 54 bends retained 25 strict results, 27 Approximate results and two foldover rejections. Relevant requirements include NFR-MEM-001–005/008, NFR-PERF-006/007/012–015 and AC-014/016/017.

### ICC display · v0.5-M5c.3 · 18 December 2026

Launch `managed/Desktop/bin/Color/Release/net9.0-windows/CurveWarp.Desktop.exe`. Build this separate copy by appending `-p:BaseOutputPath=bin/Color/` to the Release command.

1. Open a tagged Adobe RGB or ProPhoto RGB image. Wait for **ICC on** and hover to read the source and monitor names. An untagged photo uses assumed sRGB for viewing and stays untagged on export.
2. Click the button to compare with **ICC off**. Click again to restore management. The choice lasts for this editor window. Try different monitors and check the tooltip after moving most of the window across. Reactivate the editor to pick up a changed Windows profile assignment.
3. Bend a curve. Use Ctrl+1 for native-resolution inspection and hold Ctrl+B for the original. Select Lanczos 3 and hold Ctrl+I to compare bicubic. Check shadows, saturated colors, skin and semitransparent edges. Only the photograph receives the transform.
4. Export a full-resolution PNG or TIFF. Compare at actual size in a managed viewer with matching profiles and rendering intent. The saved file keeps source-space samples and supported embedded ICC. **Apply preview** remains an untagged eight-bit preview and can look different elsewhere.

**ICC !** indicates a fallback. Hover for the reason. An unsupported source can leave the display unmanaged. A missing or unsupported monitor profile uses sRGB. Files that fail existing decode or metadata checks can still be refused. The [display adapter](architecture.md#desktop-display-colors-m5c3) supports v2/v4 RGB matrix and tone curve profiles. It uses [relative colorimetric conversion](algorithms.md#icc-display-conversion--m5c3) without black point compensation. LUT profiles, soft proofing and HDR are outside this implementation. Physical monitor switching, Windows automatic color management and Photoshop CS6 appearance still require hands-on verification.

#### M5c.3 verification

Run `python benchmarks/color_management.py` after a normal Release build. For the isolated build set `$env:CURVE_WARP_OUTPUT="Color"` in the test shell. The benchmark uses NumPy, Pillow with LittleCMS, scikit-image and tifffile. Local fixtures require AdobeRGB1998.icc, ProPhoto.icm, sRGB Color Space Profile.icm, Dell_U3223QE_Native_v2.icm and Dell_U3223QE_DCIP3_v2.icm under Windows System32/spool/drivers/color. Generated files stay under build. No profile is distributed.

On Windows x64 with .NET 9, Windows reported the Dell U3223QE D6500 DCI-P3 V2 profile for DISPLAY1. All nine comparisons with LittleCMS (relative intent, optimization off) stayed within one RGB8 code per channel. The untagged reference uses analytic sRGB. Independent double-precision conversion of opaque and transparent Adobe RGB TIFFs with nonzero low bits also agreed within one code. Alpha matched exactly at display precision. The comparison PNG shows raw, converted and reference codes side by side. The astronaut fixture assigns wide-gamut profiles to stress the transform. These comparisons assess device codes before physical display.

Offscreen WPF checks cover original, corrected and bicubic inspection, unmanaged comparison, cancellation, cached profile reuse, superseded requests, malformed monitor data and a source with a LUT tag. Session replay preserved the preview. Corrected TIFF exports with management enabled and disabled had identical samples and original ICC bytes. A 512 × 512 bitmap plus conversion took 6.13 ms median over 15 trials with a 235.1 MiB test process peak in one run. These checks cover NFR-QUAL-008, 009 and 021 and support AC-014, 016 and 017.

The editor, transparency, adaptive filtering, RGB16 PNG, TIFF, full-resolution, photographic, Bézier binding, history and continuous constraint suites passed. The 54 bends retained 25 strict results, 27 Approximate results and two foldover rejections.

### Transparency and alpha-aware rendering · v0.5-M5c.2 · 17 December 2026

NFR-QUAL-001–005/007–012/014–019, NFR-MEM-001/004/005, AC-014–019. Append `-p:BaseOutputPath=bin/Alpha/` to the normal Release build for `managed/Desktop/bin/Alpha/Release/net9.0-windows/CurveWarp.Desktop.exe`. The opaque workflows below remain available.

1. Open a truecolor PNG with transparency or a flattened TIFF with one explicitly unassociated alpha channel. Check **RGBA8** or **RGBA16** in the header. The gray checkerboard marks transparency. Esc cancels opening between processing steps.
2. Bend or straighten a feature crossing a soft edge. Use Ctrl+1 to inspect after refinement, Ctrl+B for the original and Ctrl+I to compare a nondefault method with bicubic. Hide overlays with Ctrl+H. Check thin features and partly transparent edges, including the compressed side.
3. Choose **Export full resolution** and save PNG or uncompressed TIFF to retain native depth, opacity and supported ICC. The checkerboard never enters either file. Place the result over white, black and colored backgrounds to inspect for fringe colors. **Apply preview** writes a reduced RGBA8 PNG without ICC. JPEG quality 100 requires confirmation before compositing onto white and reducing to RGB8.
4. Save and reopen a session with the same original. Recheck interpolation and anti-alias settings before comparing final exports.

[Alpha-aware filtering](algorithms.md#5-geometry-validity-and-rendering) excludes hidden colors from visible interpolation and preserves all four channels in unchanged pixels. A newly filtered pixel whose alpha rounds to zero becomes transparent black. Signed filters can still ring. The editor works in encoded RGB. M5c.3 adds ICC display. Associated or unspecified TIFF extras, Photoshop layers and masks, multiple alpha channels, color-key transparency, indexed and grayscale alpha are outside this increment. See the [file and memory contract](architecture.md#6-memory-and-image-integrity).

#### M5c.2 verification

Run `python benchmarks/transparency.py` and `python benchmarks/anti_alias.py` after the normal Release build. Windows x64, .NET SDK 9.0.321, Python 3.11.3, NumPy 1.23.5, OpenCV 4.9, Pillow 11.1 and tifffile 2024.5.22. No new runtime dependency. Fixtures include saturated blue hidden under transparent pixels beside a red-orange edge, random colors with a full alpha ramp and a feathered astronaut photograph. The photograph uses resized RGB8 material. Native 16-bit camera originals, physical dialogs and Photoshop layer behavior remain unverified.

Independent readers found exact native identity, including hidden RGB, and equal PNG and TIFF output. NumPy checked 476,378 positions per interpolation method across both depths within 0.50001 channel levels. A separate integration reference checked reduced alpha. The constant foreground retained its color on white, black, green and checkerboard backgrounds. Diagonal compression checks cover crop agreement, unchanged exterior samples and hidden color for all four methods at both depths.

Offscreen WPF checks exercised the checkerboard preview, Approximate export, original, corrected and bicubic inspection. Further checks cover session replay, ICC bytes, simulated low memory, cancellation and publication races. The 6000 × 4000 RGBA16 fixture exported to TIFF in 1.72 s with an 824 MiB process peak in one run. The 54 bends retained 25 strict, 27 Approximate and two foldover rejections. The opaque editor, RGB16 PNG, TIFF, full-resolution, photographic, Bézier, history and continuous constraint regressions passed.

Before JPEG encoding, white compositing agreed with the independent calculation within half an RGB8 level. WIC still used 4:2:0 chroma subsampling with quality 100. Decoded JPEG mean absolute error was 0.55 and 0.58 levels on the two feathered photos and exceeded 18 levels on random color noise. Use PNG or TIFF for sample comparisons.

### Flattened RGB16 TIFF · v0.5-M5c.1b · 17 December 2026

NFR-QUAL-001–005/007–009/011/012/019/032, NFR-MEM-001/004/005, AC-014–019. Append `-p:BaseOutputPath=bin/Tiff16/` to the normal Release build for `managed/Desktop/bin/Tiff16/Release/net9.0-windows/CurveWarp.Desktop.exe`.

1. Open a flattened RGB16 `.tif` or `.tiff`. For a Photoshop test use a disposable copy with three interleaved channels, normal orientation, no alpha channels or layers, and no compression, LZW or ZIP. Both byte orders are supported.
2. Check **RGB16** in the header. Edit a curve, inspect with Ctrl+1 and compare with Ctrl+B. Save and reopen a session with the unchanged TIFF. The fast preview and **Apply preview** remain RGB8.
3. Choose **Export full resolution** and select **TIFF RGB16 (uncompressed)** or enter a new filename ending in .tif or .tiff. The extension takes precedence. TIFF is selected for a TIFF original. RGB16 PNG originals can also be exported to TIFF. JPEG quality 100 still requires confirmation of depth loss.
4. Compare the TIFF with a full-resolution PNG from the same state and settings. Expect equal samples. Display color may differ across viewers. The TIFF carries supported ICC bytes and the resolution reported by WIC. Other metadata such as EXIF, XMP, IPTC and Photoshop resources is omitted. Keep the original.

Only classic TIFF with a single opaque unsigned RGB16 image is supported. Opaque RGB8 TIFF, BigTIFF, multiple pages, subimages, planar storage, rotated images, Photoshop image source data and lossy compression are excluded. Strips and tiles are accepted subject to [directory and codec checks](architecture.md#6-memory-and-image-integrity). Uncompressed output needs roughly six bytes per pixel plus container overhead.

#### M5c.1b verification

Run `python benchmarks/tiff16.py` after the standard build. Windows x64, .NET SDK 9.0.321, Python 3.11.3, tifffile 2024.5.22, OpenCV 4.9 and NumPy 1.23.5. No new runtime package. The suite covers little- and big-endian ramps, strips, tiles, LZW with horizontal prediction, both Deflate codes, noise and an RGB8 astronaut image resized in 16-bit precision. The photographic fixture exercises detail and sub-byte variation. Native camera originals and physical dialogs need hands-on checks.

Independent TIFF readback verified exact identity, 300 by 240 dpi on tagged fixtures, ICC bytes, matching PNG output and 239,615 inverse-coordinate probes per kernel within 0.50001 channel levels. Tests cover session replay, original and bicubic comparison, Approximate export, malformed layouts, cancellation, simulated low memory and destination races. The RGB16 PNG suite checks the reverse export direction.

A disposable copy of the prior PoC A CS6 export `build/fixtures/before16.tif` retained all 1,255,089 channel samples through identity TIFF export. The corrected TIFF and PNG matched. This is an offline file test. No Photoshop operations were performed. The editor, full-resolution RGB8, RGB16 PNG and adaptive filtering regressions passed. The bend sweep retained 25 strict, 27 Approximate and two rejected folds.

Uncompressed TIFF exports of the resized photo took 1.74 s at 6000 × 4000 and 1.89 s at 8192 × 5464, with process peaks of 780 and 1527 MiB. Each process used a single translated line and verified the new file before publication. The larger case also decoded in 99 ms for inspection and rendered a 1920 × 1080 crop in 292 ms. Its samples matched the corresponding output region exactly. Single runs with concurrent regression activity exclude screen presentation.

### Opaque RGB16 PNG · v0.5-M5c.1 · 17 December 2026

NFR-QUAL-001–005/007–009/011/012/014–019, NFR-MEM-001/004/005, AC-014–019. Append `-p:BaseOutputPath=bin/Rgb16/` to the standard Release build for `managed/Desktop/bin/Rgb16/Release/net9.0-windows/CurveWarp.Desktop.exe`.

1. Open a flattened 16-bit RGB PNG. Check **RGB16** in the header. Drawing, dragging and **Apply preview** retain the fast RGB8 preview. Keep the original file for reopening version 1 sessions.
2. Bend a curve and press Ctrl+1. After **Full resolution** appears, compare the original (Ctrl+B) and bicubic (Ctrl+I with another method selected). All four kernels and adaptive filtering now sample 16-bit channels before reducing the result for the display. Interpolation uses encoded RGB. Use M5c.3 for ICC display.
3. Select **Export full resolution** and choose PNG for verified RGB16 output, including accepted Approximate bends. JPEG quality 100 prompts before reducing RGB16 to RGB8. An explicit filename extension still determines the encoder. Untagged PNGs stay untagged. Supported embedded ICC profiles travel with full-size output. Preview PNGs remain RGB8 without profiles.
4. Compare samples at unchanged edges and examine shadow gradients on a genuine high-depth photograph. Try a repeated edit after saving and reopening. Check the selected interpolation and anti-alias settings before comparing exports. These remain window preferences.

The opaque PNG workflow excludes transparency keys, animation, PNG EXIF, incompatible ICC and unsupported native formats. Only the embedded ICC profile is carried over. Other PNG metadata, including standalone gamma and chromaticity tags, is omitted. M5c.3 adds monitor transforms. Linear-light interpolation and Photoshop host transfer remain separate. See [ownership and file checks](architecture.md#6-memory-and-image-integrity) and [sampling](algorithms.md#5-geometry-validity-and-rendering).

#### M5c.1 verification

Run `python benchmarks/rgb16.py` after the standard Release build. Windows x64, .NET SDK 9.0.321, Python 3.11.3, NumPy 1.23.5, Pillow 11.1 and OpenCV 4.9 for independent test decoding. No additional runtime dependency. The synthetic ramp spans all 65,536 codes per channel. The noise and resized astronaut fixtures exercise odd dimensions and tile boundaries. The astronaut fixture uses 16-bit cubic resizing of an RGB8 source. It tests photographic structure and sub-byte variation, with no native camera precision claim.

OpenCV verified exact identity and native RGB16 output. NumPy checked 210,283 inverse-map probes per method across the three fixtures within 0.50001 channel levels. Checks include serial and parallel agreement, sRGB ICC bytes, JPEG quantization, session replay, cancellation, destination races, memory preflight and malformed inputs. The offscreen WPF test exercises an Approximate handle bend, exported samples and three inspection views. The anti-alias trial also exercises RGB16 diagonal compression, stationary pixels and unaligned crops for every method.

The 6000 × 4000 and 8192 × 5464 RGB16 fixtures exported in 5.26 and 9.11 seconds with process peaks of 732 and 1423 MiB. Each process decoded the original, rendered one translated line, encoded and verified the output. The larger case also decoded for inspection in 1.21 seconds and rendered a 1920 × 1080 region in 372 ms. The unaligned region matched independent PNG readback exactly. Cold inspection can exceed the one-second target. These individual measurements include concurrent test activity and exclude interactive display latency.

Generic numeric conversions initially slowed RGB8 sampling. Specializing the per-channel reads and writes brought the 512-square RGB8 Catmull–Rom median from 26.70 to 8.97 ms against 8.54 ms on Prewarm. The bilinear edit plus bitmap median was 15.43 ms against 17.40 ms. Full-resolution RGB8 export samples matched the preserved build. The EditorTests command `--replay archive.curvewarp original.jpg reference.png` also reproduced two Prewarm sessions exactly using default render settings, including one Approximate bend. The 54-bend sweep retained 25 strict, 27 approximate and two folded cases. A prepared edit took 70.9 ms versus 1011.4 ms cold in that run. Results vary with scheduling. The offscreen Prewarm screen comparison was sensitive to a longer output path that changed the measured viewport height. The standard harness passed on both builds. Physical dialogs, wider ICC coverage and native high-depth camera photographs still need hands-on testing.

### First deformation after Bind · 17 December 2026

FR-BIND-001/002, NFR-PERF-003–005. Append `-p:BaseOutputPath=bin/Prewarm/` to the standard Release build for `managed/Desktop/bin/Prewarm/Release/net9.0-windows/CurveWarp.Desktop.exe`.

Choose **Select** before finishing to refine an unbound trace. The editor prepares the solver while the trace is editable. Releasing an unbound drag or editing the trace through its menu refreshes the preparation. Clicking the draft row's broken link reuses matching preparation. Finishing with Draw line binds immediately and starts preparation for the first target edit.

Windows x64, .NET 9 Release. Run `python benchmarks/editor_trial.py` to check that preparation leaves the draft unbound, stale traces are replaced, cancelling a drag preserves usable work and the prepared JPEG edit matches the cold pixels. Run `dotnet managed/EditorTests/bin/Release/net9.0-windows/CurveWarp.EditorTests.dll --bends` for the larger case. On a 6000 × 4000 domain with a 1024 × 683 preview, one three-segment handle edit took 950 ms cold and 67 ms after 804 ms of separate preparation. These are individual solve and preview measurements excluding display. The sweep peaked at 395 MiB and retained 25 strict, 27 approximate and two folded cases.

### Adaptive anti-aliasing · M5b.3 · 17 December 2026

NFR-QUAL-001–005/014/015/018/019, NFR-PERF-012–014, AC-016/017/024. Append `-p:BaseOutputPath=bin/Adaptive/` to the standard Release build for `managed/Desktop/bin/Adaptive/Release/net9.0-windows/CurveWarp.Desktop.exe`.

**Anti-alias** starts on. Make a bend that squeezes closely spaced lines, fabric or roof tiles. Press Ctrl+1 and Ctrl+H, then pan to the compressed side. Toggle **Anti-alias** and wait for **Full resolution** after each change. Look for false bands or ripples. Mild bends can look identical. **Hold for bicubic** keeps the same anti-alias setting on both sides of the comparison.

The setting affects inspection at 100% and above and full-resolution PNG and JPEG export. Dragging, smaller previews and **Apply preview** keep their fast bilinear rendering. The setting lasts for the window and is independent of undo and saved projects. Strong compression increases render time. Extreme compression can still produce false patterns.

#### M5b.3 verification

Windows x64, .NET 9 Release. Run `python benchmarks/anti_alias.py` after the standard build. At 4× compression, Catmull–Rom reduced the RMS deviation from neutral gray from 51.99 to 0.61 levels on axis-aligned stripes and from 65.90 to 8.06 on diagonal stripes. All four methods reduced both errors by more than 80%. On a 40 × 40 crop of the astronaut photo compressed 4× in each direction, Catmull–Rom MAE against independent 4 × 4 block averages fell from 5.934 to 1.929 and SSIM rose from 0.95361 to 0.99460. One 512 × 512 filtered photo render took 35.68 ms with a process peak of 38.6 MiB. This trial excludes encoding and display.

Checks include constant-area deformation, the threshold and cap, mild bends, flat color at 16× and crop agreement. The editor trial compares inspection with PNG export in both states. The 54 bend cases yielded 25 strict, 27 approximate and two folded results. Filtering does not repair foldovers.

### Interpolation comparison · M5b.2 · 17 December 2026

NFR-QUAL-001–005/014–016/019, NFR-PERF-012–014, AC-016/017/024, TI-013, OQ-008. Append `-p:BaseOutputPath=bin/Interpolation/` to the normal Release build for `managed/Desktop/bin/Interpolation/Release/net9.0-windows/CurveWarp.Desktop.exe`.

1. Make a correction. Press Ctrl+1 for 100% and Ctrl+H to hide the curves. Pan to fine detail or a high-contrast edge.
2. Choose an **Interpolation** method below the canvas. Wait for **Full resolution**. With an alternative selected and a nonidentity correction, hold **Hold for bicubic** or Ctrl+I to inspect the same area in Catmull–Rom. Release to return. Ctrl+B still compares with the original.
3. **Export full resolution** uses the selected method for PNG and JPEG. Holding a comparison never changes the export. Choose PNG to inspect exact samples. Dragging, lower magnifications and **Apply preview** keep using the fast bilinear preview. The setting lasts for the window, including across photo changes. It is independent of history and is omitted from version 1 session files.

#### M5b.2 verification

Windows x64, SDK 9.0.321. Run `python benchmarks/editor_trial.py` and `python benchmarks/full_resolution.py` after the standard build. The first uses a 512² astronaut photograph with a known distortion. Timings are medians of seven warmed CPU renders on one fixed map, excluding encoding and display. The last column measures the largest excursion beyond either gray level on a warped 32-to-224 step edge.

| Method | Median | MAE | PSNR | SSIM | Halo (levels) |
|---|---:|---:|---:|---:|---:|
| Bilinear | 4.47 ms | 1.845 | 33.58 dB | .97839 | 0 |
| Catmull–Rom | 7.82 ms | 1.741 | 33.61 dB | .97956 | 14 |
| Mitchell–Netravali | 21.96 ms | 1.975 | 33.50 dB | .97768 | 7 |
| Lanczos 3 | 37.58 ms | 1.720 | 33.59 dB | .97986 | 23 |

Keep Catmull–Rom as the default. Lanczos 3 slightly improved SSIM and MAE on this fixture but increased ringing and render time. Try Mitchell on edges with visible halos. These examples cannot establish a universal photographic preference. Compression filtering remains separate.

The editor process peaked at 250.2 MiB through the comparison and 1106.8 MiB across all tests. Independent NumPy weights agreed within rounding (0.50001 levels) on 294,423 probes per method across noise, edge, JPEG and tagged PNG/JPEG fixtures. Tests cover stationary exteriors, identity, repeatability, switching during refinement, offscreen WPF comparison and PNG readback on an Approximate edit. The photo, Bézier, binding history and continuous regressions passed. The 54-bend sweep retained 25 strict, 27 approximate and two rejected folds. Physical comparison controls and sustained large-photo use need hands-on testing.

### Shortcuts and hand panning

FR-UI-028/031/033, AC-016/017. Build with `-p:BaseOutputPath=bin/CurveMenu/` for the separate executable at `managed/Desktop/bin/CurveMenu/Release/net9.0-windows/CurveWarp.Desktop.exe`.

| Command | Shortcut |
|---|---|
| Fit | Ctrl+F |
| Actual pixels | Ctrl+1 |
| Hold for original, release to return | Ctrl+B |
| Hold for bicubic comparison | Ctrl+I |
| Draw | Ctrl+P |
| Show or hide overlays | Ctrl+H |
| Open photo / open session | Ctrl+O / Ctrl+Shift+O |
| Save session | Ctrl+S |
| Undo / redo | Ctrl+Z / Ctrl+Y |

F, O and P remain aliases for Fit, original and Draw. Enter, Esc and Delete retain their editing functions. Fit and original comparison also work from the radius box. Ctrl+O remains reserved for opening a photo.

Zooming leaves the current tool active. In Draw (FR-CURVE-001), the crosshair stays visible and a left press immediately places an anchor. The second press of a double-click finishes the trace without adding another anchor. Double-clicking the first point leaves Draw active. The dashed guide is temporary and stays out of history and saved sessions. While editing, left-drag a visible curve or control to reshape it. Protected lines remain locked.

In **Select**, a four-way arrow over a line means dragging moves the whole curve (FR-CURVE-019). A square center marks a movable anchor (FR-CURVE-013). A round center marks a Bézier handle. Hold Ctrl over either control to move the entire curve. An arrow with a small padlock means the line is protected and cannot be moved, even with Ctrl held. Hovering leaves the selection unchanged.

Hover over a visible curve in **Select** to outline its row in **Curves**. Hover over a row to outline the corresponding curve on the photo (FR-UI-005, FR-VIS-002). The selected row stays blue. Protected curves participate and hidden curves stay hidden. Moving away clears the temporary outlines.

Right-press a visible line or anchor to open its menu immediately. This gesture never starts a pan, even if the pointer moves. A finished unbound trace keeps editing priority. A protected feature offers Unbind before editing. Pan only with the right mouse button. In Select, right-drag the background. While drawing, right-drag anywhere on the canvas. The open palm indicates panning. Panning keeps unfinished anchors and never adds an Undo record.

### Full-resolution inspection · v0.5-M5b.1 · 17 December 2026

FR-UI-033, NFR-PERF-006/012/013/014, NFR-QUAL-001/003/014/015, AC-017. Append `-p:BaseOutputPath=bin/Inspection/` to the normal Release build for the separate executable at `managed/Desktop/bin/Inspection/Release/net9.0-windows/CurveWarp.Desktop.exe`.

1. Press **100%** or **Ctrl+1**. The status changes from **Refining…** to **Full resolution**. At 100% each original image pixel occupies one physical display pixel. The command keeps the current center where possible, shifts the view inward near an edge and centers each dimension that fits. Wheel zoom stays anchored to the pointer. Higher magnification enlarges individual pixels.
2. Hold **Ctrl+B** or the **Original** icon in View to compare the same region. Ctrl+H hides curves and grid. During a drag or pan the fast preview returns. Release and pause to refine the new view. Ctrl+F fits the photograph again.
3. The corrected crop uses the accepted map, including Approximate bends. Compare with the lossless PNG at 100%. JPEG compression, viewer color management and monitor presentation can affect comparisons. The screen still ignores embedded profiles. **Apply preview** continues to save the capped raster.

The [inspection worker](architecture.md#full-resolution-inspection--m5b1) retains one decoded RGB8 source while inspecting (about 128 MiB at 8192 × 5464). Only the visible destination is rendered. If refinement fails, hover over **Preview only** for the reason. Zoom below 100% and return to retry.

#### M5b.1 verification

Run `python benchmarks/editor_trial.py` and `python benchmarks/full_resolution.py` after the standard build. On Windows x64 with SDK 9.0.321 the 1537 × 1023 tagged JPEG produced a 1046 × 954 crop at 150% display scaling. The first refinement took 131 ms and a superseding pan took 139 ms including the 90 ms delay in one run. The editor harness peaked at 1008.4 MiB. The original and corrected crop bytes and offscreen WPF interior pixels matched their references. Checks also cover zoom, original comparison, drag release, Undo, Fit cancellation and odd synthetic regions reaching the image boundary.

On the 8192 × 5464 resized photographic fixture, decode took 169 ms and an unaligned 1920 × 1080 region took 264 ms with 340.1 MiB process peak through that point. Every byte matched the corresponding PNG crop. This engine measurement excludes WPF and scheduling. Photo, Bézier, binding history and continuous regressions passed. The bend sweep retained 25 strict, 27 approximate and two folded requests. Physical input, mixed-DPI monitors and sustained memory use still need hands-on testing.

### Export full resolution · v0.5-M5a · 16 December 2026

FR-DEF-042, NFR-QUAL-001–005/009/011/014/015/019, NFR-PERF-012/014/015, NFR-MEM-001/004/005, NFR-REL-001–009. Standalone checks cover AC-001/008/012/014/016/017/019/020/023/024 in part. RGB16, wider profile testing and transparency remain open.

Build normally for the tests, then append `-p:BaseOutputPath=bin/Jpeg100/` to the Release solution build for the separate executable at `managed/Desktop/bin/Jpeg100/Release/net9.0-windows/CurveWarp.Desktop.exe`.

1. Open an opaque RGB8 JPEG, PNG or basic BMP, or reopen a matching version 1 session. Use normal orientation. Full-resolution export carries a readable embedded RGB ICC profile from JPEG or PNG into the new file. **Export full resolution…** offers lossless PNG and JPEG quality 100 at the original pixel dimensions. JPEG originals default to JPEG, and PNG or BMP originals default to PNG. **Apply preview…** still saves the smaller interactive raster.
2. Finish or cancel the current edit, resolve any rejected target and commit or discard any pending radius. Both export commands accept **Approximate** corrections. The label reports the maximum curve fitting error in original pixels. It does not reduce output resolution or interpolation quality. Export never adjusts targets or changes the mesh.
3. Choose the file type and filename. An explicit .jpg, .jpeg or .png extension takes precedence. With no extension the selected type determines the format. Watch the status line for validation, decoding, percentage rendered, encoding and verification. Cancel or Esc stops work before publication. The editor retains the photo and history. Replacing an existing image requires confirmation. The status line shows the saved path. A failed export displays the destination and reason in a dialog.
4. Inspect the image externally at 100%. It omits overlays and other metadata, including print resolution. Expect more detail than the bilinear preview. Export samples the immutable full-resolution original with the [selected interpolation method](algorithms.md#interpolation-comparison--m5b2). Use PNG for exact identity and unchanged pixels, including for JPEG input. JPEG is a smaller sharing option. Its lossy encoding can change samples even without deformation. Keep the original and session for future edits.

Unreadable ICC profiles, rotated or mirrored EXIF JPEG, PNG EXIF, animated PNG, transparency and extended BMP headers are unsupported. Untagged inputs stay untagged. Apply preview still omits profiles. This historical build predates the ICC display in M5c.3. No guarantee of matching viewer color appearance, compression antialiasing, preservation of camera metadata or Photoshop interaction. The [memory and file protocol](architecture.md#standalone-full-resolution-export--m5a) describes resource and cancellation limits.

#### M5a verification

JPEG quality 100 · The editor trial verified unit quantization steps and unchanged ICC bytes in the exported JPEG. Compared with the same bend in PNG, MAE was 0.277, PSNR 51.57 dB and SSIM 0.99737. The separate 1537 × 1023 JPEG trial took 118 ms with a 187.8 MiB process peak including earlier checks.

Earlier JPEG quality 95 trial · The 1537 × 1023 editor fixture exported the same Approximate bend with its embedded profile as a 308,238-byte JPEG and 1,576,846-byte PNG. Pillow read back both. JPEG versus PNG measured MAE 0.489, PSNR 48.48 dB and SSIM 0.99464. Results depend on image content. The separate full-resolution harness measured 112 ms for JPEG at the same dimensions with 185.2 MiB process peak including earlier checks. Synthetic noise, tagged and untagged photographs, cancellation during JPEG verification and both extensions passed. The native file picker and larger JPEG exports still need hands-on tests.

ICC export follow-up · The editor and full-resolution trials independently read back the saved PNGs with Pillow. Embedded sRGB profile bytes matched for JPEG and PNG inputs, including a JPEG with both EXIF color space and ICC, an Approximate bend and session reopening. The desktop adapter matches the JPEG APP2 segments to the Windows color context and verifies the output profile before publishing. No profile conversion is requested. Other profiles and native file dialogs still need hands-on testing. The 512² tagged PNG and JPEG exports took 59 and 51 ms with 90.8 and 93.9 MiB process peaks. Across 28,752 probes per tagged input, channel error stayed below 0.5 levels. An existing destination and missing directory both triggered the failure callback and left the editor usable.

Accepted bend follow-up · The 54-bend sweep now calls final validation for every accepted map. All 25 strict and 27 approximate corrections passed, with two folds still rejected (9.69 s, 312.8 MiB peak). The editor trial exported a bent JPEG to both PNG sizes, checked preview bytes and full-size pixels against the unchanged accepted map, and revalidated the reopened session and an additional binding. The editor process peaked at 1072.2 MiB.

Windows x64, .NET SDK 9.0.321, Python 3.11.3. Run `python benchmarks/full_resolution.py` after the normal Release build. Each large case runs in a fresh process on a resized local astronaut JPEG with one translated line. Export time includes validation, decode, render, encoding, verification and publication. Peak working set includes setup. These are single runs on smooth enlarged images. Detailed originals may take longer to encode.

| Original | Bicubic render | Total export | Process peak |
|---|---:|---:|---:|
| 6000 × 4000 | 826 ms | 2.420 s | 429.5 MiB |
| 8192 × 5464 | 1201 ms | 3.487 s | 596.5 MiB |
| 33000 × 2200 | 1448 ms | 3.865 s | 705.6 MiB |

Independent NumPy kernel weights at engine inverse coordinates agreed within 0.5 channel levels on 33,969 noise and 168,981 photographic probes, including tile boundaries. Identity and serial versus parallel output matched exactly. Checks include cancellation during rendering and verification, destination races, metadata rejection and absence of encoder-added tags. The editor harness checks stationary exteriors, strict revalidation with late protection and overlapping edits, simulated low memory, cancellation, grid exclusion and identical reopened output. The memory check exercises the estimate, not OS exhaustion.

The editor, photo, Bézier binding, binding history and continuous constraint regressions passed. Editor photo SSIM improved from .61740 to .97839. The 54-bend trial retained 25 strict, 27 approximate and two rejected folds. Native dialogs, visual quality on real large originals and Photoshop remain untested.

### Save and reopen · v0.5-M4

FR-SESSION-001–007, AC-014/025, NFR-SEC-009/010. Append `-p:BaseOutputPath=bin/Sessions/` to the Release build for the separate test executable at `managed/Desktop/bin/Sessions/Release/net9.0-windows/CurveWarp.Desktop.exe`.

1. Choose **Save session…** (Ctrl+S). The dialog starts in the original photo's folder and replaces its extension with `.curvewarp`. For example, `summer.trip.png` becomes `summer.trip.curvewarp`. You can choose another folder or filename. Confirm replacement to update an existing file. You can save an unfinished trace or an accepted Approximate preview. Finish or cancel a drag or two-reference fit, resolve a rejected edit and commit or discard any pending radius first.
2. Keep the original photo. The session contains its filename and fingerprint, with no folder path or image pixels. You can rename or move the photo. Re-encoding it or changing metadata changes the fingerprint. The [format notes](architecture.md#7-persistence-recovery-and-privacy) describe retained geometry, including earlier traces that may have been deleted.
3. Choose **Open session…** (Ctrl+Shift+O). The editor checks the open photo and then the saved photo name in the session folder before asking you to locate the original. A different photograph, damaged file, unsupported version or failed preview check leaves your current work in place. Esc cancels the background operation.
4. Check the selected curve, hidden rows, influence, protection, source overlays and grid. Continue an unfinished trace or edit a target. Reopening starts at Fit with fresh Undo and Redo stacks. There is no automatic save or crash recovery in M4.

#### M4 verification

On Windows x64 with SDK 9.0.321, the 641 × 479 synthetic case with a 321 × 240 RGB8 preview saved 1,011 bytes in 520.4 ms including verification and reopened in 354.3 ms in one run. Cost depends on the geometry needed to rebuild prior captures. The complete editor harness peaked at 922.9 MiB.

`python benchmarks/editor_trial.py` checks exact preview bytes, 1,001 source positions per segment and the result of the same subsequent edit. Cases include binding and protection after deformation, deletion, curve splitting, modes, visibility, influence, reset, conversion, drafts and an approximate correction. WPF command checks exercise both photo selection paths, cancellation, continued drawing and fresh history. Negative cases include equal-size photo substitution, malformed data, unsafe entries, unsupported versions, altered results and preservation of the previous save on failure or cancellation. Native file dialogs and Photoshop are outside these automated checks.

### Influence and editor controls · v0.5-M3

FR-DEF-001/004/008/016/019–024/026/028/037/042, FR-STR-003, FR-VIS-004, FR-UI-006/009, FR-HIST-001–003, AC-005–009/016/018/023/024.

Build the solution normally for the automated checks. Append `-p:BaseOutputPath=bin/Influence/` to the Release build for the separate test executable at `managed/Desktop/bin/Influence/Release/net9.0-windows/CurveWarp.Desktop.exe`.

1. Select a visible bound curve in the **Curves** panel. **Influence radius** stays below the list and shows the setting for the selected curve. It is disabled when no curve is selected or the selected curve is hidden, unbound or protected (FR-UI-005/006, FR-DEF-001/004). Replace **Full** with a positive radius in original image pixels. Press Enter or **Set**. Gold text indicates an uncommitted value. Esc in the box restores the current setting. **Full** restores the previous unrestricted behavior. Each new moving curve starts at Full. Hidden curves keep their settings and remain active.
2. Turn on **Grid** to see how the correction moves a regular grid drawn in original coordinates. Try a smaller radius to concentrate the correction near the feature. Smooth falloff wraps around both endpoints. A radius too narrow for the mesh or the requested movement can cause a rejection. Increase the radius or reduce the movement. The editor keeps the last accepted result and never increases a manual radius on its own.
3. Each moving curve has its own setting. For an exact stationary exterior, set a finite radius for **every** moving curve. A Full curve allows the shared solution to extend across the image. Protection and the fixed edges still apply. The [solver notes](algorithms.md#fixed-influence-in-the-editor) describe how overlap and the conservative cutoff work.
4. In **Straighten**, the icons from left to right are **Best fit**, **Horizontal**, **Vertical** and **Two references** (FR-STR-001/003/004/005, FR-UI-031). Hover over an icon for its action. **Two references** starts with cyan points at the ends of the selected target. Drag either along the curve. Click the highlighted checkmark or press Enter to project onto their line. Esc cancels. Coincident references and projections that collapse or reverse the trace are rejected. A successful fit takes one Undo step.
5. **Reset all** removes all curves and restores the original preview in one undoable step. **Close photo** closes the photo and clears history after confirmation when edits are present.
6. **Apply preview…** writes a new opaque RGB8 PNG from the accepted preview without overlays. It requires confirmation for replacement and refuses invalid drafts and unfinished work. The preview is capped at 1024 px on the longer side and carries no original ICC profile or metadata. It cannot resume an editing session. Use Export full resolution for original dimensions. Apply to the active Photoshop layer remains open.

#### M3 verification

On Windows x64 with SDK 9.0.321, the 500 × 500 RGB8 fixture translates a 200 px horizontal line by 5 px with a 100 px radius. Across the five reference distances on a normal and two end caps, maximum position discrepancy was 0.045125 px. Every pixel center outside the capsule had identical RGB bytes. Tests cover per-curve radii, disjoint edits, overlapping targets in reverse edit and binding order, mixed Full and finite settings, protection after deformation, cancelled and invalid settings and restoring Full.

The editor harness checks reference preservation and cancellation, an infeasible radius, history, grid display, Reset all, session clearing and an exported 1024 × 682 PNG decoded back to the exact preview bytes with the grid enabled. It also checks refusal of unconfirmed replacements and export of accepted approximate bends. Review `preview.grid.png` and `preview.export.png` under the new ignored build/editor-* directory. These offscreen tests drive the placement and command methods. Physical dragging, native dialogs and sustained editing on large photographs need hands-on testing.

The expanded editor test process peaked at 742.6 MiB. On the separate 512² photographic fixture, cached edits including bitmap creation measured 14.50 ms median and 17.04 ms p95. SSIM improved from .61740 to .97839. Timings exclude display presentation.

The Full setting retained 25 strict results, 27 approximate results and two rejected folds in the 54-bend sweep (9.07 s, 343.6 MiB peak). The photo, Bézier binding, binding history and continuous constraint Python regressions passed. Both Release builds completed with zero warnings and errors. SHA-256 checks matched all ten desktop files in the Influence output to the standard Release build.

### Editing existing curves · v0.5-M2

FR-CURVE-011–016, FR-BIND-003–005, FR-PROT-002, FR-UI-019, FR-VIS-001, FR-HIST-001–003, AC-010/012/018/023.

Select a row under **Curves** to edit it. The editor numbers rows by their current position. Undo and Redo restore the operation's selection.

| Command | Result |
|---|---|
| Drawing… | After the first point, a temporary row appears below the existing curves. You can scroll the list while drawing. Finish to replace the row with the new curve, or press Esc to cancel. The empty list keeps its dark background (FR-UI-005, FR-CURVE-001). |
| Eye beside each curve | Click the eye to hide that curve and its controls without changing selection. Click the crossed-out eye to show it again. Hidden curves still affect the correction. Undo and Redo restore visibility, and Desktop saves it with the session (FR-UI-019). |
| Curve name | Double-click the label between the lock and bin. Enter or click elsewhere to save, or press Esc to cancel. Clear the name to restore **Bound**, **Protected** or **Unbound**. Names can be up to 100 characters. Hover over a shortened label to see it in full. Undo and Redo include renaming (FR-UI-017). |
| State beside the eye | Click the open lock (**Bound**) to protect the current position. Click the closed lock (**Protected**) to unbind. Click the cyan broken link (**Unbound**) to bind to the current photo with Full influence. Each step keeps the row, name, visibility and selection. Undo restores the previous state (FR-BIND-001/003, FR-PROT-002, FR-UI-027). |
| Reset to source (FR-BIND-004) | Right-click a visible bound curve and choose **Reset to source** to return its target to its original source and retain a stationary constraint. On a corrected preview the original position can differ from where you drew the curve. |
| Unbind from the line menu | Right-click a bound line to unbind directly. Unbinding removes its contribution and recomputes the remaining constraints, so the photo may change. The cyan trace stays editable without affecting the photo. Several curves can be unbound at once. Use the bin to discard one. |
| Bin at the right of each row | Click the bin to delete that curve, including a hidden or protected curve. Away from anchors, Delete targets the selected curve. Check the curve number and choose Yes to remove its contribution, or No to cancel. Deleting another row keeps your current curve selected. Deleting the last curve restores the original. Undo restores the deleted curve (FR-BIND-005). |

Desktop writes version 4 when the saved history includes unbinding, refining a listed unbound curve or rebinding. Older builds cannot open version 4. Keep a separate copy for older builds. Other sessions still use version 3 for custom names and version 2 otherwise.

Right-click the first or last square of an unbound trace or the endpoint of a freshly drawn line and choose **Continue drawing** (FR-CURVE-001, FR-CURVE-002). Click to extend that end. Esc restores the original. A fresh automatic binding or protection is temporarily suspended and replaced when you finish drawing. If the original binding is no longer available for direct extension, unbind first. Saving during an extension preserves the placed segments as a finished, editable trace.

After **Unbind** on a protected curve, **Continue drawing** selects **Draw protection** at either endpoint. Finishing protects the extended curve again. To make it movable instead, switch to **Draw line** before finishing.

Right-click the selected line away from its anchors and choose **Insert anchor**. This also works on a finished unbound trace. Right-click an interior square to change its tangent type or remove it. Removal fits a replacement cubic and can change the shape. Hover over an anchor and press **Delete** to perform **Remove anchor**. If the menu omits that command, Delete over the anchor does nothing. At least two anchors must remain. For endpoints, unbind the curve first. Protected curves also require unbinding before you can edit interior anchors (FR-CURVE-012).

- **Auto** preserves the original editor behavior. Bound handle drags move the opposite arm proportionally. Unbound handles move independently.
- **Corner** moves each arm independently. **Smooth** aligns the arms while preserving the opposite arm's length. **Symmetric** mirrors both direction and length. Converting uses the outgoing arm as the reference. Alt and Shift still override the drag for independent and mirrored motion respectively.
- A changed command takes one history step. If the new configuration cannot be solved, the previous curves and photo stay available. Releasing a guard can change surrounding pixels even if all remaining targets stay on their lines.

#### M2 verification

Use the normal Release build for `python benchmarks/editor_trial.py`. To keep a separate test copy, append `-p:BaseOutputPath=bin/Curves/` to the solution build and launch `managed/Desktop/bin/Curves/Release/net9.0-windows/CurveWarp.Desktop.exe`.

On Windows x64 with SDK 9.0.321, the editor harness passed the [management and history checks](../managed/EditorTests/Program.cs). They cover insertion at parameter .37, source correspondence across merged and split cubics, two moving targets, reset of an inverse capture, hidden controls, early and late protection, deleting consecutive guards, cancellation, Undo and Redo. The 641 × 479 geometry fixture used a 321 × 240 raster and 1,001 independent probes. Offscreen WPF tests exercise the buttons and anchor commands directly. Physical pointer placement and context-menu interaction still need hands-on testing.

The expanded test process peaked at 596.3 MiB. The 512² photographic trial measured 14.89 ms median and 15.88 ms p95 for cached edits with bitmap creation. SSIM improved from .61740 to .97839 and PSNR from 16.88 to 33.58 dB. The 54-bend geometry trial retained 25 strict, 27 approximate and two rejected folds in 9.29 s with a 343.6 MiB peak. These measurements exclude monitor presentation and do not measure sustained use with many curves.

The photo, Bézier binding, binding history and continuous constraint Python regressions passed. Both Release builds completed with zero warnings and errors. SHA-256 checks matched all ten files in the separate desktop output to the tested standard build.

See [existing bindings](algorithms.md#existing-bindings--v05-m2) for the inverse display approximation and anchor fitting limits. A reset on a previously corrected photo may show more handles than the initial trace. The dashed display is an approximation of the source on that photo. Reset uses the captured inverse directly.

### Editing history · v0.5-M1 · 15 December 2026

FR-HIST-001/002/003/006, FR-DEF-028, NFR-PERF-012, NFR-MEM-001, AC-012/016/018/023.

- While drawing, Undo and Redo step through the last 50 anchor clicks. Esc cancels the unfinished trace without replacing the existing Redo branch. Finishing records the trace and automatic binding or protection separately. Undo once to refine the unbound trace and again to undo its creation or extension. Each subsequent unbound drag is one operation. Esc on a temporary draft from Select or Undo steps back past its retained refinements and creation. Redo can recover the trace.
- Bind and Protect each record one operation. Undo restores the editable trace. Redo restores the original correspondence, including features captured on a corrected preview. Esc during capture keeps the trace editable.
- Each completed anchor, handle or whole-curve drag and each straightening command records one changed result. If a release fails after a valid intermediate preview, Undo reverses the accepted part of the drag. Redo restores only that valid result. An unchanged or wholly rejected edit adds nothing.
- During a drag use Esc to cancel. While a released edit is still processing, Undo cancels that pending edit. During history navigation, rapid commands update the requested position. Esc stops a pending restore at the last displayed state.
- A new committed edit replaces the Redo branch. Selection alone, zoom, pan, comparison and overlay visibility consume no entries. The editor restores the selection associated with each command. View settings stay independent. Once an entry expires, the earliest remaining state can already contain corrections.

The [history implementation](architecture.md#standalone-history--v05-m1) shares the immutable original and retains validated geometry. Restoring an older correction can require preview rendering. The first new edit after a restore may rebuild a numerical factor. Memory use depends on the mesh and captured curves. The history panel and Photoshop history remain separate work. Session files omit Undo and Redo stacks.

#### History verification

Release builds on the existing Windows x64 SDK 9.0.321 setup passed with zero warnings and errors. For the separate test build append `-p:BaseOutputPath=bin/History/` to the normal solution build. Launch `managed/Desktop/bin/History/Release/net9.0-windows/CurveWarp.Desktop.exe`. SHA-256 comparisons matched all ten desktop output files to the tested standard Release build.

- `python benchmarks/editor_trial.py` passed. The 512² RGB8 history test undid and redid 50 operations, verified pixel hashes and source and target positions, then exercised eviction, cancellation and branching. Across 151 restores the median was 11.70 ms and p95 was 12.78 ms. Process peak through that test was 143.6 MiB. Timings include preview sampling and exclude WPF presentation, hash checks and the next edit.
- Offscreen WPF tests exercised the buttons and shortcut handlers, a 100-update unbound drag, cancellation during protection, a rejected release following a valid intermediate frame, approximation status, rapid navigation, two moving curves, restored preview protection and editing after restoration. The expanded process peaked at 515.1 MiB. Photographic SSIM improved from .61740 to .97839. Physical keyboard and mouse interaction and long sessions on large originals still need hands-on testing.
- The 6000 × 4000 bend sweep retained 25 strict, 27 approximate and two rejected folds in 9.44 s with 311.6 MiB peak. The photo, Bézier binding, binding history and continuous constraint Python regressions passed.

## Implementation and limits

- [Editing](../managed/Editing) depends on Engine alone. The [desktop](../managed/Desktop) owns file decoding, input, command routing, display and hit testing. WPF draws a single surface with high-quality bitmap scaling and constant-size controls in device-independent units. Double-precision positions remain in original pixel coordinates. Zoom, selection, comparison and tracing never call the solver (FR-UI-001–003/032/033/035–037/042, FR-VIS-002/009/011).
- FR-CURVE-001–003/013/014/019/021, FR-STR-001/004/005, FR-TRANS-001/007. Initial straight cubics have handles at thirds. Joined endpoints move together. Straightening projects all controls onto the centroid line. Estimate arc-length moments by subdivision until control polygon excess is at most 1e-6 px per piece or depth 18. Use the major covariance axis for Best fit. Check the quadratic projected derivative and reject reversal or collapse. Fixed borders can preclude the requested line. Two-reference fit remains open.
- FR-BIND-001/002/010, FR-PROT-001/003, FR-DEF-019–024/026/028/030/037/038. Conforming meshes now permit clipped last cells. For long side L in original pixels, use the smallest odd pitch at least L / clamp(4√L, 100, 240). This bounds grid size and avoids implicit spacing halving. Require at least two cells per dimension. Initial protection defines the domain before moving binding. Later protection captures the accepted preview without changing the domain. Moving edits share a fixed original-coordinate system and cached reduced Cholesky factor. The editor first checks moving curves to 0.05 original px. If needed, the preview allows up to half a preview pixel between samples. Curved protection always retains its 0.002 original px budget. Straight guard chords are stationary to numerical tolerance. Sharp, clustered, near-border or large-scale edits may be rejected. Hard samples and protection retain their original tolerances.
- NFR-PERF-012, NFR-QUAL-001/003/014/019. Keep the encoded file snapshot and one immutable RGB8 preview, longest side up to 1024. The WPF decoder ignores profiles. EXIF orientation is unhandled. Reject unsupported pixel formats and multiple frames. Render by scaling both triangles into raster coordinates, then bilinearly sampling encoded RGB once from that preview. Never sample a previous correction. M5 adds full-resolution inspection and standalone export. RGB16, transparency and color-managed display remain open.
- The UI captures a provisional path. One worker runs at a time per editor. Session forks copy mutable binding records, share frozen correspondences and reuse factors serially. During a solve the newest pointer path replaces the waiting draft. During the same drag, display completed validated frames while keeping the newest pointer overlay, then solve the newest waiting path. The photo can briefly trail the overlay. Release issues a new revision immediately. Supersession cancels pending work and checks the revision again on the dispatcher before publishing pixels and geometry. Individual factorizations, decode and bitmap creation remain noninterruptible. Dragging the selected stroke within 6 device-independent units translates it from its starting geometry. Controls take priority within 9 units. Unbound translation changes only the trace (FR-CURVE-019, FR-TRANS-001). Memory budgets and sustained latency need further work.

## Verification · 14 December 2026

Windows build 26300 x64, SDK 9.0.321, Windows Desktop 9.0.23, local CSparse 4.4.1 matching the PoC B hash. Python 3.11.3, NumPy 1.23.5, SciPy 1.13.0. SDK 10 absent. No SkiaSharp in the project cache. WPF alone built without additional packages. Release build passed with zero warnings. No Photoshop invocation.

[Editor checks](../managed/EditorTests/Program.cs) and [photo driver](../benchmarks/editor_trial.py) write to a fresh ignored build/editor-* directory. Review preview.png for the offscreen WPF layout and comparison.png for distorted, corrected and clean images.

| Trial | Observed |
|---|---|
| 641 × 479 domain, 321 × 240 raster | Independent inverse samples agreed within half a channel level. 1,001 stationary probes within 1e-7 px. Preview bind retained the map and all bytes. Conflict and fold rejected. |
| 512² local astronaut, known distortion, two absolute eight-part targets and straight guard | SSIM .61740 → .97839, PSNR 16.88 → 33.58 dB, MAE 16.407 → 1.845. Continuous bound .049906 px. Reversing target edits and returning after repeated edits reproduced pixels. |
| Same photo, CPU, warmed process | Decode 30.8 ms, first two edits together 152.6 ms. 21 cached updates including bitmap creation median 14.26 ms, p95 16.60 ms. One preparation. |
| 1537 × 1023 resized JPEG, 1024 × 682 preview | First WPF Best fit command 106.0 ms through dispatcher publication. Offscreen 1100 × 720 layout. Whole test process peak working set 183.2 MiB including earlier fixtures. |

The follow-up WPF checks exercise FR-VIS-009/011 and FR-HIST-003. They toggle overlays, reject hidden and missed strokes, translate a bound cubic by 8 original pixels through two pointer updates, check changed photo bytes during the drag, verify fixed source correspondence, cancel and undo, and exercise original comparison press and release. These checks drive the drag methods and routed comparison events offscreen. Physical mouse capture and sustained display latency still need hands-on testing.

Also passed viewport, control continuity, cancellation, stale completion, failed draft retention, undo and exact encoded snapshot checks. Re-ran continuous and Bézier managed tests, photo_trial.py and binding_history.py including SciPy verification. These timings exclude monitor presentation. The photo recovery trial supplies known targets. The JPEG checks UI commands and scaling. Neither establishes perceived smoothness or photographic usefulness on manually traced horizons. Next test real landscapes and buildings at several DPI settings, sustained dragging, sharp joins, larger originals and limited memory before changing solver or rendering defaults.

## Bound handle follow-up · FR-CURVE-014, FR-DEF-024/028

A single handle drag can produce a discontinuity in the derivative of the requested displacement at a join. A fixed triangle containing the join may have no affine motion that fits both sides within 0.05 px. For a bound join, apply the negative drag delta to the other handle scaled by its starting arm length divided by the dragged arm length. This preserves alignment at initially aligned joins, keeps the dragged point at the pointer and avoids snapping corners. A dragged arm shorter than 1e-6 px has no reliable ratio and moves independently. Alt requests independent movement and Shift requests symmetry. The same validation applies in every mode. No source or solver changes during the drag.

In a local 6000 × 4000 geometry probe, build equal-width straight cubics through anchors (650 + 4500i/n, 1710 + 114i + h sin(πi/n)) for n = 1, 3, 5 and h = 0, 330. Move the first handle of the middle segment down by 10, 30, 60, 120 and 240 px from the initial trace. The one-segment cases coincide. The previous 61 px pitch with independent handles accepted 8/30 requests. A 27 px pitch alone accepted 10/30. Linked motion and 25 px pitch accepted 21/30, including all 10 and 30 px cases. Rejections still occurred on larger bends across short segments. This small sweep does not estimate success on user photographs.

Release editor checks include an endpoint handle, both directions at a join, unequal arms, Alt, Undo, changed JPEG pixels and independent forward probes. On the same setup as above, first JPEG Best fit took 261.0 ms with 11 px pitch versus 101.1 ms with 17 px pitch. Peak working set was 293.0 MiB for the expanded test process. The 512² cached median and p95 were 14.33 and 16.50 ms. The denser fixed grid costs preparation time and memory. Sustained interaction on large photographs remains unmeasured.

## Larger bend previews · FR-DEF-024/026/028/037/039, NFR-PERF-014

For every photo, check each moving cubic against 0.05 original px first. Only on a curve accuracy failure, automatically bound the same solved map again with half the smaller original-to-raster dimension ratio in original pixels. This caps the Euclidean error at half a preview raster pixel independently of zoom. At 6000 × 4000 with a 1024 × 683 preview this allows about 2.93 original px. The bound is conservative. Magnification can reveal discrepancies. Hard sample checks (1e-7 original px), protection, fixed perimeter and fold rejection are unchanged. All moving curves use this preview policy. The editor never shortens a requested move. Approximate frames survive release and binding with a visible label. Both standalone exports keep that accepted bend. Full-resolution rendering rechecks the accepted error bound before sampling.

As a provisional warning, report strong local distortion when a triangle shrinks below one quarter or grows above four times its source area. This does not block a valid edit or detect all anisotropic stretching. No border changes or remeshing in this experiment.

Run `dotnet managed/EditorTests/bin/Release/net9.0-windows/CurveWarp.EditorTests.dll --bends` after a normal build. This repeats the 6000 × 4000 probe above with linked handles, adding 480, 960, 1440 and 1920 px requests, a blank RGB8 preview raster and 1001 independent probes per segment. Of 54 requests, 25 met strict precision, 27 more passed at preview precision and two folded. Four accepted edits crossed the area warning threshold. A separate 0.5 original px probe accepted 41/54. The preview sweep ran in 9.37 s with a 344.0 MiB peak on the same workstation. This is a geometry stress test, not a photographic success rate.

The earlier opt-in experiment used a separate bin/Bends output while the normal editor was locked. The editor harness passed including strict rejection, checkbox retry on a JPEG, changed pixels, no-jump additional binding, strict recheck, Undo, conflict and fold rejection. Cached 512² median/p95 15.14/15.86 ms, first JPEG command 352.2 ms, expanded process peak 413.5 MiB. Managed Bézier regressions passed.

## Fixed photo edges · FR-DEF-030/037

The editor keeps all four photo edges fixed for the entire session. Automatic approximation changes only the permitted preview error between samples. When an edit would fold the mesh, the editor keeps the last valid preview. Try a smaller move or trace farther from the edge.

The retired movable-edge experiment extended the domain by roughly one seventh of the shorter dimension on each side. On the 1537 × 1023 fixture that allowed a 320 px translation of a near-border line, but exposed strips could smear as edge pixels repeated. Switching domains after binding also required rebuilding the mesh and validating captured correspondences across two triangulations. A measured rebuild took 398.8 ms. The fixed-edge workflow removes these options and the extra domain.

## Protect a feature on the current preview · 15 December 2026

FR-PROT-001/003, FR-BIND-010, FR-DEF-020/026/028. A protection curve requires zero further displacement relative to the accepted frame where it was drawn. Early protection still defines stationary mesh edges in original coordinates. After the first moving binding, Protect feature captures the accepted inverse correspondence and fixed preview destinations. It keeps the same map, bitmap, original-coordinate mesh and energy. The next target edit rebuilds the constrained factor once.

For a straight segment, constrain endpoints and every crossing of the captured destination mesh. Within each triangle the change from the captured image to the new image is affine. A genuinely curved subarc has three noncollinear points, so holding it exactly fixes the whole triangle. An initial experiment with dense chord samples produced ill-conditioned equations. Instead, recursively test cubic control hulls against triangle half-planes and fix the vertices of touched faces at captured positions. Ambiguous contact at depth 20 counts as a hit. This conservative approach may also hold geometry close to a curved trace. It does not lock a region of pixels.

Every subsequent solve validates the complete trace with a 0.002 original px protection budget, independent of moving-curve preview quality. Subdivision can reach depth 32 for protection near strongly compressed triangle crossings. Conflicts and unresolved bounds leave the last accepted frame intact.

Release build and editor harness passed on the existing Windows SDK 9 setup. Checks include protection between binding and the first edit, byte-identical protection after deformation, 1001 independent probes per line or cubic after another correction, simultaneous initial protection, conflict rejection, moving edges, WPF selection and Undo. Straight drift stayed below 1e-7 px and curved drift within 0.002 px. The expanded process peaked at 513.2 MiB. The separate 512² fixture measured 18.40 ms median and 26.17 ms p95 for cached edits and bitmap creation. The 54-bend sweep, continuous and Bézier regression checks passed. These timings do not measure sustained dragging with many protected curves.
