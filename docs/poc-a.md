# PoC A · CS6 filter discovery and pixel exchange

13 December 2026 · v0.1 · [PRD](prd.md) TI-001, TI-002, TI-004, FR-HOST-001, FR-HOST-002, FR-HOST-013, AC-013, NFR-COMP-006

## Local evidence

| Check | Result |
|---|---|
| OS and host | Windows 11 AMD64 build 26300. Photoshop.exe 13.0.1 (20120808.r.519), PE machine 8664. |
| VS 2022 Community | Toolset 14.44.35207 present, cl.exe file version 19.44.35219.0. No standard Windows Kits 10 bin directory or matching x64 ucrt.lib found in checked locations. A cached resource compiler alone does not establish a complete build environment. |
| Working native setup | Visual Studio 11.0 x64 compiler 17.00.50727.1, static CRT, Windows Kits 8.0 x64 libraries and rc.exe 6.2.9200.16384. Temporary local PoC choice to avoid installing tools. Revisit before distribution. |
| CMake | Absent from PATH. `%LOCALAPPDATA%\Android\Sdk\cmake\3.22.1\bin\cmake.exe --version` reported 3.22.1-g37088a8-dirty. No generator tested. |
| Managed and numerical tools | `dotnet --list-sdks` returned 6.0.428, 9.0.306 and 9.0.321. Python 3.11.3 imported NumPy 1.23.5 and SciPy 1.13.0. No managed or solver dependency for this filter. |

No existing PIFilter.h or Cnvtpipl.exe was located in the searched development, program and user folders. With authorization, fetched [Adobe's CC SDK](https://github.com/AdobeDocs/photoshop-cpp-sdk/tree/7e9aca4353a3d4615e9522f47521bf840fb4388c) into ignored `build/adobe`. Keep the SDK private and review the [agreement](https://github.com/AdobeDocs/photoshop-cpp-sdk/blob/main/LICENSE.md) before distribution. CS6 compatibility remains an empirical question.

## Reproduce from the repository root

For a fresh checkout with permission to use the SDK, obtain the pinned files once. The current workspace already has them.

```powershell
git clone --filter=blob:none --sparse https://github.com/AdobeDocs/photoshop-cpp-sdk.git build/adobe
git -C build/adobe checkout --detach 7e9aca4353a3d4615e9522f47521bf840fb4388c
git -C build/adobe sparse-checkout set pluginsdk/photoshopapi pluginsdk/samplecode/resources
```

Run `.\native\build.cmd` to build or `.\native\build.cmd test` to build and run the standalone check. Both use the local Visual C++ 2012 and Windows Kits paths above. Adobe CnvtPiPL 22.1 converts [CurveWarp.r](../native/CurveWarp.r) to a Windows resource script. The resource declares filter interface 4.0, x64 PluginMain and RGB/RGB48. The output is `build/x64/CurveWarp.8bf`. No deployment step is included.

## First build · standalone discovery result

The build passed. DUMPBIN reported x64, undecorated PluginMain and imports from USER32.dll and KERNEL32.dll. [SmokeTest.cpp](../native/SmokeTest.cpp) loaded that binary, located PiPL 16000 and called the exported entry point with synthetic SDK records. Invalid dimensions returned paramErr. Both dialogs matched the expected text and closed automatically. Start returned userCanceledErr and the FilterRecord bytes and data slot were unchanged.

Three additional consecutive runs of the same executable passed.

| Size source | Pixels | Active channels | Bits per channel |
|---|---|---|---|
| Legacy imageSize | 641 × 479 | 3 | 8 |
| imageSize32 with different legacy values | 40001 × 257 | 4 | 16 |

The first build reported the host's image size and active planes, which may include alpha. It requested no tiles and always cancelled after the dialog. These fixtures exercise field selection and formatting only. They cannot verify CS6 menu enablement, actual channel semantics, large document support or rollback.

## CS6 discovery and launch passed · 13 December 2026

The user copied CurveWarp.8bf into the CS6 x64 Plug-ins folder and launched Photoshop. Curve Warp appeared under Filter. Invoking it displayed a dialog with image dimensions and bit depth. This confirms FR-HOST-001 and provides initial evidence for FR-HOST-002 on CS6 13.0.1 x64.

A read-only SHA-256 check matched the installed `Plug-ins\Davico\CurveWarp.8bf` to `build/x64/CurveWarp.8bf` at the time of the report. Both hashes were `C554A416CF02AFD6609EA23E38968CF713FD96CBD4980AD9C10775806D82724C`.

The user also confirmed that the dialog displayed the active channel count and that dismissing it left the document unchanged (FR-HOST-013, AC-013). This observation covers cancellation before pixel transfer. Exact metadata values and separate checks of history and the modified flag were not recorded.

## Second build · pixel exchange

[CurveWarp.cpp](../native/CurveWarp.cpp) offers Copy unchanged, Invert RGB and Cancel. Cancel is the default. [Transfer.cpp](../native/Transfer.cpp) exercises FR-HOST-003 and FR-HOST-004 on a full flat RGB background with three active planes, no selection and no mask. Transfer requires the 32-bit coordinate record and advanceState. Other cases retain the metadata display with both transfer buttons disabled.

The filter requests one plane at a time in rectangles up to 256 × 256 pixels during Start. Each callback supplies host-owned buffers. Input and output have independent positive byte strides and contiguous samples. Identity copies sample bytes without conversion. Inversion subtracts from 255 or provisionally 32768. Unexpected RGB16 samples above 32768 fail inversion. The host's internal range still needs confirmation. No full image is allocated. Abort or callback failure stops requests and returns an error to Photoshop. The host must discard any pending output.

### Standalone evidence

The tested second build had SHA-256 `54D45717CEBEEC5DA065CA4AB4900ED484CAA003A04A3B3761FD50FBD8176BCF`. The installed copy still matched the first build at the time of this check.

`.\native\build.cmd test` passed on the local setup above. The harness loaded the new .8bf and drove the actual buttons with simulated host callbacks. For each operation and depth, it checked all three planes of a 259 × 257 fixture across 12 requests, including edge tiles, endpoint values, odd row strides, unchanged input and untouched output padding. It checked disabled controls for a selection, cancellation before transfer and after four requests, a host memory error, missing output, short rows and out-of-range RGB16 inversion. These tests verify returned errors, not Photoshop rollback.

### CS6 13.0.1 x64 results · 13 December 2026

With CS6 closed, backed up the original filter to `build/CurveWarp-metadata.8bf.bak` and replaced only `Plug-ins\Davico\CurveWarp.8bf` with the second build. SHA-256 matched the respective builds above before and after testing. The second build remains installed.

Both dialogs displayed the correct dimensions, three active channels and the expected bit depth. The table counts differing channel samples in uncompressed RGB TIFF exports from CS6. Cancel, Copy unchanged and immediate Undo were compared to the CS6 export before filtering. Invert RGB was compared to CS6's built-in Invert on a duplicate of the restored image.

| Fixture | Samples per comparison | Cancel | Copy unchanged | Invert RGB | Undo inversion |
|---|---:|---:|---:|---:|---:|
| 641 × 479 RGB8 | 921,117 | 0 | 0 | 0 | 0 |
| 803 × 521 RGB16 | 1,255,089 | 0 | 0 | 0 | 0 |

- Cancel (Escape for RGB8, button for RGB16) left two history states, Open active and the saved flag true. Copy unchanged added one Curve Warp history state and set the saved flag false despite identical pixels. Inversion added one more state. Undoing the inversion returned to the copy state.
- RGB8 inversion matched 255 minus each input sample. For RGB16, 1,324 exported samples at 32768 remained 32768, one above a naive 65535 minus sample calculation. All other sums were 65535. The result matched native Invert and was consistent with a 0–32768 internal range on these ramps.
- The first RGB8 Ctrl+Z attempt after a scripted TIFF export left the inversion intact. Edit → Undo was disabled after the export. Step Backward restored the baseline. Repeating inversion and choosing Edit → Undo Curve Warp immediately, before any export, restored the baseline on both fixtures.

This verifies FR-HOST-001 through FR-HOST-004 and dialog cancellation (FR-HOST-013, AC-013) for the tested flat RGB cases. Mid-transfer cancellation and failure rollback in CS6, large documents, alpha, selections, profiles and other modes remain unverified. Both fixtures were closed without saving over them.

### Repeat the CS6 checks

Use the second build only after authorized deployment with Photoshop closed. Confirm that the three buttons appear. The original metadata-only build cannot run these checks.

1. Open the disposable files `build/fixtures/rgb8.tif` (641 × 479) and `rgb16.tif` (803 × 521) one at a time. Use the flat RGB background, all three color channels and no selection. Keep color settings and bit depth unchanged.
2. Save a reference copy from CS6 as `before8.tif` or `before16.tif` in the fixtures directory. Use uncompressed, interleaved TIFF without layers for all exports. A CS6 export baseline isolates changes during TIFF import, particularly at 16 bits.
3. Choose Filter → Curve Warp → Curve Warp... and check dimensions, three active channels and depth. Cancel and check history, modified status and content (FR-HOST-013, AC-013).
4. Run Copy unchanged and save a second copy as `copy8.tif` or `copy16.tif`. Compare with the reference below. Require zero changed channel samples.
5. Run Invert RGB and export the result. Compare against a separate native Invert on a duplicate of the reference. For the Undo trial, start from the unchanged pixels, run Invert RGB again and immediately choose Edit → Undo Curve Warp. Only then export and compare with the reference. Close without overwriting the original fixture.

The optional [fixture tool](../benchmarks/pixel_exchange.py) uses the existing Python environment with NumPy and tifffile 2024.5.22. Run `python benchmarks/pixel_exchange.py` once in a fresh workspace. The current workspace already has both files. Generation refuses to overwrite files. The comparator checks decoded samples, dimensions and depth. It excludes file metadata and profiles.

```powershell
python benchmarks/pixel_exchange.py --compare build/fixtures/before8.tif build/fixtures/copy8.tif
python benchmarks/pixel_exchange.py --compare build/fixtures/before16.tif build/fixtures/copy16.tif
```

To recheck all eight comparisons against the retained local CS6 exports, run from PowerShell at the repository root.

```powershell
foreach ($depth in 8,16) {
    foreach ($step in 'cancel','copy','immediateUndo','invert') {
        $reference = if ($step -eq 'invert') { 'native' } else { 'before' }
        python benchmarks/pixel_exchange.py --compare "build/fixtures/$reference$depth.tif" "build/fixtures/$step$depth.tif"
        if ($LASTEXITCODE) { throw "Mismatch in $step RGB$depth" }
    }
}
```

Separate local comparator self-checks detected a deliberately changed single sample at both depths.
