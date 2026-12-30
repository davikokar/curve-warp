# M6e | Photoshop active layer and transparency

This candidate addresses FR-HOST-005, FR-HOST-006, FR-HOST-013 and NFR-QUAL-010. Check layer properties separately for NFR-QUAL-033.

## Scope

Select the Background or an editable RGB8 or RGB16 raster layer and all three color channels. The editor shows the target alone. Apply returns that target to Photoshop. The adapter never enumerates other layers to composite or replace them. The filter rectangle must be nonempty and inside the image. No expansion outside that rectangle is requested. Limits remain 300,000 pixels per side and 512 MiB of packed samples.

Selections, protected transparency, mask targets, mask planes and extra alpha channels are outside this trial. The PiPL advertises only flat and editable-transparency cases without selections. CS6 may disable the menu for other cases. Do not rely on Smart Filters, groups or masked layers.

## Automated checks

Build both Release targets with M6e as described in AGENTS.md. Use M6e for CURVE_WARP_BRIDGE and CURVE_WARP_OUTPUT.

- The native harness checks a layered Background, nonzero offsets, partial tiles, padded rows, channel order, invalid targets, callback errors and mid-transfer aborts.
- Run `python benchmarks/apply.py --layers` and repeat without the flag. At 641 × 479 and 1537 × 1023 the simulated host matched every returned sample to Desktop PNG for identical edits at both depths. The larger fixture includes an ICC profile. RGBA fixtures include hidden color, fractional coverage and opaque pixels. RGB16 and alpha use the same CS6 0–32768 mapping.
- Run bridge.py for bad metadata, interrupted sessions, invalid alpha, digest failures and cancellation. Run capture.py for capture, inspection and depth regressions. Use the Desktop suites in AGENTS.md for file workflows.

## Pre-installation evidence

The eight simulated Apply comparisons covered 15,035,120 RGBA and 11,276,340 RGB samples with zero mismatches after host rounding. Native tests rejected 14 incompatible layer cases at each depth. The bridge rejected interrupted, malformed and stale transfers. RGB capture passed through 33,000 × 1,025, including 24 and 45 MP fixtures. Desktop editor, full-resolution, transparency, anti-aliasing and RGB16 PNG tests passed. The default Dell profiles were absent. All nine LittleCMS comparisons using the [setup](setup.md) AppleRGB and ColorMatchRGB overrides agreed within one RGB8 level.

Desktop RGB16 TIFF tests passed through 8192 × 5464. At that size the RGB16 and RGBA16 suites verified full samples, inspection crops, profiles, JPEG output and retries after cancellation and simulated failure. Peak process memory during the cached RGBA16 second TIFF export was 1146.9 MiB. This is Desktop evidence only.

An installer rehearsal used a disposable copy of M6d.4. Injecting an error between the two changed files restored all eight original SHA-256 hashes. Retrying installed the complete candidate in that copy.

## Live CS6 evidence

All eight installed files matched the M6e manifest. CS6 x64 opened the disposable 800 × 600 RGB8 Layer8.psd with Feathered grid active over a blue checkerboard Background. M6e received the full canvas in RGBA8. The editor showed only the orange grid with feathered boundaries and a transparent hole. Horizontal straightening moved the hole and grid together and enabled Apply. Discard and return left the original composite visible, Feathered grid selected, History at Open and the modified indicator absent. This was a visual and History check. A subsequent live RGB8 Apply added one History state and marked the document modified.

Comparing the saved layered PSD files in build/M6e/Live8 showed 221,961 changed upper-layer pixels including 65,836 changed alpha values. All 256 opacity levels remained, with 36,013 partially transparent pixels. The transparent hole moved down 41.11 pixels. All 480,000 Background pixels, layer names, blend modes, opacity settings and ICC bytes matched the baseline.

After Save As a Copy, CS6 disabled Undo. Step Backward restored both layers and the composite exactly but left the modified indicator on. Repeating the deformation and using Ctrl+Z immediately after Apply returned History to Open and cleared the indicator. The saved undo8.psd matched baseline8.psd exactly for both layers including alpha, layer bounds, composite and ICC. Use separate runs for saved Apply evidence and immediate Undo.

### RGB8 Background isolation

With Background selected in undo8.psd the editor showed only the 800 × 600 blue checkerboard in RGB8. Apply added one Curve Warp state. Immediate Ctrl+Z returned to Open and cleared the modified indicator. Both layers and the composite in bg-undo8.psd matched undo8.psd exactly. Step Forward after Save As recalled the prior upper-layer edit, so the Apply comparison used a fresh copy of the verified restored PSD with the same two-point horizontal straightening.

In bg-apply8.psd, 173,304 Background pixels and 90,601 composite pixels changed. The upper layer had zero differences across all four channels, including the 35,688 partially transparent pixels. Its bounds, layer names, blend modes, opacity settings and ICC profile matched. The comparison used decoded PSD layer planes in document coordinates.

### RGB16 active layer and transparency

CS6 x64 opened a disposable 3200 × 2400 RGB16 PSD tagged with sRGB IEC61966-2.1. The upper layer contained a gradient grid with feathered edges and a transparent hole above a checkerboard Background. The CS6 baseline differed from the generated source by at most one full-range unit in visible samples. Comparisons used decoded 16-bit PSD layer planes in document coordinates against that baseline.

M6e showed only the upper layer in RGBA16 mode. Two-point Horizontal straightening with Full influence, bicubic Catmull-Rom and anti-aliasing reported Approximate with a 1.56 original pixel bound. Apply added one History state. Immediate Ctrl+Z cleared the modified indicator. In undo16.psd both layers, alpha, bounds and ICC matched baseline16.psd exactly.

Repeating the edit for apply16.psd changed 3,722,157 upper-layer pixels including 1,051,727 alpha values. The hole moved down about 164 pixels and 573,653 pixels retained fractional opacity. Changed alpha samples spanned all 32,769 CS6 levels. Among pixels opaque before and after, changed red, green and blue samples had 6,343, 20,062 and 17,558 distinct values respectively. All 7,680,000 Background pixels and all 3,144 ICC bytes matched. This checks native sample depth and isolation, independent of geometry tolerance. Local evidence is under build/M6e/Live16.

### RGB8 rejection checks

Tested Ctrl+F with Curve Warp as the last filter on three disposable copies of the 800 × 600 two-layer fixture. All started unmodified and remained unmodified before the evidence exports. No attempt added a History entry. The three saved copies matched the CS6 baseline exactly for Background RGB, upper-layer RGBA, composite and ICC. Evidence and reject.py are in build/M6e/Live8.

- **Failed rejection for Lock Transparent Pixels.** The editor opened in RGBA8 despite the upper layer's PSD transparency flag and lspf value 1, both confirmed in the saved copy. Escape returned to Open without editing. Apply on locked transparency was not attempted. The simulated protected filter case alone is insufficient to establish this guard on CS6.
- **Selection passed.** CS6 disabled both Curve Warp entries. The rectangular selection remained active and History stayed at Rectangular Marquee.
- **Layer mask passed.** With RGB targeted on a layer carrying an enabled Reveal All mask, M6e displayed its unsupported-target message before editor launch. With Layer Mask targeted directly, CS6 disabled the filter. History stayed at Open. CS6 stored the unchanged white mask with default 255 and empty bounds.

### Lock Transparent Pixels correction

FR-HOST-005, FR-HOST-006 and FR-HOST-013 apply. Reopening protected-after.psd in CS6 and invoking the original installed M6e with Ctrl+F reproduced the RGBA8 launch. Escape closed it without applying. The adapter previously relied on the filter case and plane counts to infer editability. CS6 can expose editable RGBA on a transparency-locked target.

The native candidate reads the SDK Property Suite's simple propTargetLayerLock value for editable RGBA targets before capture and again in Output::publish. Transparency or composite locks block editing. A position-only lock permits in-place resampling. A missing, incomplete or failing property callback or an unwritten result blocks editing. Background processing stays on the flat path because Backgrounds inherently protect transparency.

Run native\build.cmd M6e test. The simulated host supplies editable planes and independent lock bits at both depths. It checks the filter warning, cancellation before any input or output requests, unavailable property handling, late locks and failed lock reads before output. Unlocked layers and layered Backgrounds remain positive controls.

The candidate in build/M6e/LockFix/Release changes only CurveWarp.8bf. Native simulated-host checks passed for the two lock diagnostics at both depths, no capture or writes on rejection, late lock changes, callback failures and retry. The bridge and capture suites passed. All eight simulated RGB and RGBA Apply comparisons matched Desktop across 26,311,460 samples after host rounding. Desktop editor, transparency and anti-alias suites passed. An installer rehearsal injected failure after replacing the filter in a disposable copy, verified restoration of all eight original files and passed on retry. The installed files still matched the original M6e manifest at the end of pre-install testing.

**Live CS6 verification passed for protected transparency.** All eight installed files matched `build/M6e/LockFix/SHA256.txt`. On disposable copies of the original RGB8 reproducer (800 × 600) and a tagged RGB16 fixture (3200 × 2400), CS6 displayed “Unlock transparent pixels and image pixels on the active layer before using Curve Warp.” The editor stayed closed, History remained at Open and neither document became modified. Separate PSD saves in `build/M6e/LockFix/Live` showed zero changed samples on both layers at both depths, including alpha and hidden RGB. Lock state, layer bounds, attributes and ICC data matched.

On unlocked RGB8 and tagged RGB16, Apply set the modified indicator and immediate Undo cleared it. The RGB8 Background opened and cancelled cleanly. On the 3200 × 2400 RGB16 fixture, the editor opened in RGBA16 and applied a horizontal correction. After a single Undo, a separate layered PSD save matched the original Background and upper layer exactly, including hidden RGB, alpha, ICC bytes, bounds and layer attributes. The History panel entry count was not independently captured on this retry.

## Interrupted layer output (FR-HOST-013)

Run `native\build.cmd M6eRollback test` to build a separate diagnostic under `build/M6eRollback/x64`. It uses the M6e capture and tile writer with a private inverted RGBA buffer. It bypasses the editor. The ordinary M6e build excludes this entry point and fault injection.

Simulated checks passed for protected layers, a failed output callback, cancellation, injected filter error and retry. The harness verified all four inverted planes at nonzero offsets through tile 3 of 6 for RGBA8 and tile 5 of 9 for RGBA16. The corrected M6e bridge harness also passed its output and recovery checks.

**Live CS6 x64 layer rollback passed on 28 December 2026.** Each trial targeted Feathered grid over a separate Background on a fresh disposable PSD. The diagnostic inverted RGB and alpha and stopped after writing half the tiles. Yes injected cancellation (−128) and No injected a filter error (−30100). Only the error trials showed Photoshop's additional filter module interface message.

| Fixture | Cancel checkpoint | Error checkpoint | Changed samples in either layer |
|---|---|---|---|
| RGB8, 800 × 600 | 6 of 12 | 6 of 12 | 0 in both trials |
| RGB16, 3200 × 2400 | 65 of 130 | 65 of 130 | 0 in both trials |

Before Save As, all four documents remained unmodified with History at Open. No Undo was used. Separate layered saves in `build/M6eRollback/Live` matched the original Background RGB, upper-layer RGBA including hidden color, ICC bytes, bounds, lock state and layer attributes. RGB8 composites also matched. All four input files retained their original hashes. These trials cover halfway cancellation and filter errors. Host callback failures were tested only in simulation.

With CS6 closed, the corrected M6e filter was restored. All eight installed files matched `build/M6e/LockFix/SHA256.txt`. The temporary diagnostic remains outside Photoshop discovery.

## Live CS6 checklist

Use a small RGB8 document and a larger tagged RGB16 document, both disposable. Include an offset raster layer with feathered transparency over a distinct Background. Save independent lossless references for each layer before testing.

1. Target the upper layer. Confirm the editor shows only that layer. Warp across an edge and discard. Verify pixels, History and modified status.
2. Repeat and Apply. Check alpha, edge color, untouched Background, ICC, layer order, opacity and blend mode. Verify a single History step and exact Undo.
3. Target the Background with both layers present. Verify the upper layer stays identical. Check protected transparency, selection and mask rejection.
4. Verify rollback after interrupted layer output separately. Simulated failures establish adapter behavior only. Earlier Background rollback evidence does not establish layer rollback.

The eight installed M6d.4 files and their SHA-256 manifest are preserved under `build/M6e/M6d4-backup` and `build/M6e/M6d4-backup-SHA256.txt` outside Photoshop discovery.
