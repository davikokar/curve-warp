# PoC B · Standalone deformation engine

14 December 2026 · v0.1 · [PRD](prd.md) FR-HOST-014, FR-AUTO-001/002, TI-008 through TI-013, TI-020

The [solution](../managed/CurveWarp.sln) builds and runs independently of Photoshop and the UI. The first trial supports a cached sparse solve at preview scale. The most consequential photographic finding was nearly one pixel of error away from accurately constrained curves. Adding known correspondences helped far more than refining the grid on this fixture. Keep solver and rendering decisions provisional.

## Reproduce on Windows x64

Windows 11 build 26300, i7-9700, 31.8 GiB usable RAM, CPU only. VS 2022 Community present. `dotnet --list-sdks` returned 6.0.428, 9.0.306 and 9.0.321. SDK 10 is missing. The CLI used SDK 9.0.321, runtime 9.0.23 and the net8.0 asset of CSparse 4.4.1. No IDE or .NET 10 validation. The [package manifest](https://www.nuget.org/packages/CSparse/4.4.1) declares LGPL-2.1-only and no dependencies for that asset. Retain the package outside version control. Review distribution separately.

Use a local copy of the [NuGet archive](https://api.nuget.org/v3-flatcontainer/csparse/4.4.1/csparse.4.4.1.nupkg) at `build/csparse.4.4.1.nupkg` (already present here). Observed SHA-256 `826F26D6F251E2CAE794378C5E24012E19D0E34A4D6621713170C3A03DB694D5`. From the repository root in PowerShell run the following in one session.

```powershell
$env:DOTNET_CLI_HOME="$PWD\build\cli"
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE='false'
$env:NUGET_PACKAGES="$PWD\build\packages"
$env:NUGET_HTTP_CACHE_PATH="$PWD\build\http"
dotnet restore managed/CurveWarp.sln --source build -m:1
dotnet build managed/CurveWarp.sln -c Release --no-restore -m:1 -p:UseSharedCompilation=false
python benchmarks/compare_solver.py
python benchmarks/photo_trial.py
```

Python 3.11.3, NumPy 1.23.5, SciPy 1.13.0. The Windows comparison uses psutil 6.1.1. The photo trial uses Pillow 11.1.0 and scikit-image 0.23.2 with its local astronaut.png. These are development tools only. Each photo run creates an ignored build/poc-b-* directory. Open grid.png for input, single correction and joint correction. Open photo.png for reference, distorted input and joint bilinear result.

For just the C# checks run `dotnet managed/Trials/bin/Release/net9.0/CurveWarp.Trials.dll test build/new-trial` with a fresh output directory. The console harness exits nonzero on failure and refuses to overwrite RGB files. It avoids extra test packages for this experiment.

## Sparse reference comparison

[Python driver](../benchmarks/compare_solver.py) · [reference](../benchmarks/reference_solver.py) · [managed trial](../managed/Trials/Program.cs)

Each measurement starts a fresh process. Python exports seed 42 triangle indices, targets and final solution in little-endian binary. C# independently builds the squared five-point free-grid Laplacian and symmetric constraint blocks with weights 0.5, 0.3, 0.2. Fixed outer vertices are eliminated before squaring. Both solve the same indefinite system using LU. CSparse uses pivot tolerance 1 and two sequential column solves per frame. SuperLU solves two columns together with one OpenBLAS thread requested.

One assembly and factorization, one warm-up then 30 cached updates. Milliseconds below exclude residual checks from solves. Assembly includes Python random generation or managed matrix construction after fixture input. Startup and JIT effects can affect first calls. Peak is the whole process working set through checks, including runtime, imports, sparse storage and temporary buffers. Factor nonzeros use provider-reported conventions. These are single runs, with different orderings and allocation strategies.

| Grid / rows | Provider and ordering | Assembly | Factor | Median | p95 | Peak MiB | LU nonzeros | Max hard px |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| 65×44 / 20 | SuperLU MMD_AT_PLUS_A | 3.96 | 13.45 | 0.528 | 0.680 | 47.7 | 372621 | 4.00e-14 |
| | SuperLU COLAMD | 3.99 | 15.98 | 0.434 | 0.505 | 47.5 | 335411 | 8.97e-14 |
| | CSparse Aᵀ+A | 12.50 | 66.32 | 1.218 | 1.562 | 40.8 | 367957 | 4.80e-14 |
| | CSparse AᵀA | 12.30 | 75.19 | 1.080 | 1.545 | 42.8 | 350738 | 1.37e-13 |
| 129×87 / 100 | SuperLU MMD_AT_PLUS_A | 10.47 | 255.64 | 5.814 | 6.174 | 83.8 | 3742382 | 1.51e-13 |
| | SuperLU COLAMD | 9.31 | 112.33 | 3.704 | 4.247 | 69.1 | 2154380 | 1.77e-13 |
| | CSparse Aᵀ+A | 20.47 | 836.56 | 10.471 | 10.934 | 114.1 | 2963636 | 1.85e-13 |
| | CSparse AᵀA | 20.67 | 478.64 | 8.349 | 8.591 | 99.0 | 2257784 | 1.21e-13 |
| 257×172 / 250 | SuperLU MMD_AT_PLUS_A | 30.14 | 6255.86 | 47.594 | 52.258 | 378.7 | 32107622 | 1.33e-13 |
| | SuperLU COLAMD | 29.11 | 732.15 | 20.041 | 22.550 | 193.4 | 12547878 | 1.62e-13 |
| | CSparse Aᵀ+A | 46.06 | 11355.87 | 65.496 | 66.804 | 719.2 | 18782817 | 2.79e-13 |
| | CSparse AᵀA | 43.33 | 4962.82 | 48.660 | 49.329 | 555.6 | 13743332 | 3.41e-13 |

AᵀA and Aᵀ+A describe minimum-degree orderings only. Both factor the original system. Matrix nonzeros matched at 33,472, 138,819 and 560,804. Across all frames the maximum scaled equation residual ‖Ax−b‖∞ / max(1, ‖b‖∞) was 1.68e-13 (per column in C#, across both columns in Python). Maximum component difference against final COLAMD results including multipliers was 2.16e-10. The harness rejects nonfinite values or errors above 1e-7.

Prefer MinimumDegreeAtA for the next managed trial. At roughly 64 px spacing on the reference photograph it met the provisional 10 ms solve budget in both runs (8.15 and 8.35 ms medians). Refactorization takes nearly half a second. At approximately 32 px the solve alone misses budget. Constraint count changes with grid size. No frame-rate or full-photo claim follows.

## Geometry and pixels

[Automated scenarios](../managed/Trials/Scenarios.cs) · [mapping](../managed/Engine/Deformation.cs) · [renderer](../managed/Engine/Renderer.cs)

Use 512×512 image coordinates, 8 px square cells split top left to bottom right, positive Y down. The fixture supplies explicit perpendicular correspondences to fixed lines. Trace samples are spaced 8 px along X or Y. Each sample contributes barycentric displacement weights on its original triangle. All active rows share one global solve. The fixed rectangular boundary and consistent orientation are essential to this trial. Reject nonfinite values and signed area ratios ≤1e-6. This cutoff is experimental.

Independent checks every 0.5 px starting 0.25 px from the endpoint measure Euclidean forward error. Compare NFR-QUAL-023/024 and AC-002/003/004/007.

| Feature | Mean px | Maximum px | Minimum signed area ratio |
|---|---:|---:|---:|
| Horizon alone | 0.00190 | 0.00589 | 0.89318 |
| Horizon with vertical edge and protection | 0.00169 | 0.00480 | 0.85719 |
| Vertical edge in same solve | 0.00983 | 0.02265 | 0.85719 |
| Two opposite bows with protection, each | 0.00154 | 0.00375 | 0.86680 |

- FR-PROT-003. Protected y=256 stayed within 2.85e-14 px. The asymmetric case measured zero. The horizon alone moved the unprotected midpoint by 11.67 px.
- AC-008/023, NFR-REL-008. Conflicting duplicate targets, moving fixed edges and NaN failed. Moving one target to (80,310) triggered rejection at signed area ratio −1.66649. An earlier valid mapping remained usable.
- AC-001/009/016, NFR-QUAL-001 through 004. Zero displacement copied bytes exactly. Reordering and returning after 20 edits reproduced identical corrected bytes. Reset restored identity. The original remained intact.
- A prepared warp copies and sorts source positions, merges exact duplicates and serializes factor access. Rebuild for changed sources or grid. Solves return independent read-only mappings. Cancellation is cooperative between solves and triangles. Preparation and individual LU calls cannot be interrupted. Tests exercise pre-cancellation only.
- The CPU renderer visits destination triangles in fixed order, gives the first covering face ownership within 1e-10 barycentric tolerance and rejects uncovered pixels. It samples original interleaved RGB8 at half-integer centers, clamps edges and rounds bilinear values to nearest even in encoded RGB. Identity faces bypass interpolation. No alpha or profile processing.
- One joint run measured 112.48 ms preparation, 2.87 ms cached update including checks and 11.15 ms bilinear render. The full test process peaked at 273.6 MiB through the synthetic checks, including multiple systems and the refinement experiment.

## Photographic control

[Photo trial](../benchmarks/photo_trial.py) applies a known smooth distortion to a local 512×512 RGB8 photograph. Ideal (x,y) maps to (x, y + 12 sin(πx/512) sin(2πy/512)). The fixture inverts this relation by iteration and uses cubic sampling to create the input. The engine receives that input once and corrects traces corresponding to y=128 and 384 while protecting y=256. Compare with the undistorted reference. MAE is mean absolute error in channel levels. SSIM is averaged over RGB channels.

| Output | MAE | PSNR dB | SSIM |
|---|---:|---:|---:|
| Distorted input | 16.407 | 16.88 | 0.61740 |
| Nearest | 2.233 | 31.52 | 0.96951 |
| Bilinear | 1.848 | 33.58 | 0.97841 |
| Bilinear with four extra known traces | 0.904 | 40.58 | 0.99330 |
| Analytic coordinates with SciPy bilinear | 0.898 | 40.62 | 0.99334 |

The corrected photograph visibly restores alignment with some softening. Compare geometry over all ideal pixel centers separately from sampling. Mean / maximum field error was 0.20511 / 0.97508 px. With identical samples on a 4 px grid it was 0.20486 / 0.98004 px. With four additional traces at y=64, 192, 320 and 448 on the original grid it fell to 0.00833 / 0.04403 px. On this distortion, sparse feature information and the assumed bending model limit recovery more than grid resolution. Additional traces use known ground truth unavailable in ordinary editing.

## Open decisions

[Cubic and binding tests](bezier-binding.md) exposed a 0.1896 px dependence on binding order. The [fixed-domain experiment](binding-history.md) removed that difference for matched requests through six stages while preserving pixel-identical binding. Preview retracing and sparse off-curve accuracy remain open.

The [off-curve trial](shape-preservation.md) improved smooth-bow recovery by computing bending on corrected triangles, at higher cost and with regressions on skewed distortions. Keep the source metric as default. Deterministic local refinement closely matched uniform fine-mesh curve accuracy with fewer vertices. It cannot recover missing off-curve information.

The [photographic cue trial](photographic-cues.md) tested four fixed alternatives with the cached factor. Long horizontal tracks improved recovery on a rotated masonry photograph but damaged intentionally curved lines. Displacement screening improved narrow distortions at the expense of broad ones. All four remain opt-in experiments.

The [continuous polyline investigation](continuous-constraints.md) resolves between-sample drift on the tested conforming meshes. Use the explicit polyline API for those experiments. The original point-based API remains a comparison baseline.

- [Matched rigid MLS trials](rigid-mls.md) favor biharmonic deformation on the current fixtures and expose between-sample protection drift for both methods. Test other propagation models, real horizon, facade and foliage corrections, compression and ringing. One synthetic distortion cannot establish final photographic quality.
- Exercise clustered and intersecting constraints, near dependence, local support, repeated binding and non-square edge cells. This prototype requires complete square cells. It handles exact duplicates and fixed conflicts but lacks general rank diagnosis. Protection covers a line of geometry, not a pixel mask.
- Recheck on SDK 10. Measure cancellation during work, fixed row counts, smaller active domains, alternative providers and tiled rendering before scaling to 45 MP. Test RGB16, alpha, ICC and antialiasing separately. No changes to [PoC A](poc-a.md) or host evidence.
