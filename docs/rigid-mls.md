# PoC B · Rigid MLS and biharmonic deformation

14 December 2026 · [PRD](prd.md) TI-008 through TI-013, FR-DEF-020/024/030/037, FR-PROT-003, NFR-QUAL-023/024/027, AC-002/007/008/009/016/023

**Keep biharmonic deformation as the working baseline.** It gave the best off-curve accuracy, shape preservation and photo reconstruction on these fixtures. Rigid MLS prepared faster and used less memory. Its cached update advantage disappeared as sample count increased. Neither approach guarantees exact protection between constraints.

## Reproduction and scope

Use the [PoC B environment and Release build](poc-b.md). Run `python benchmarks/photo_trial.py` for the original tests and `python benchmarks/compare_deformation.py` for 28 matched and sensitivity runs. The second command creates an ignored build/mls-* directory with results.json, comparison.png, shape.png, mesh vertices and local RGB buffers. In comparison.png the rows show reconstruction, position error on a shared 0–6 px scale, and reconstruction with four extra traces. Columns are biharmonic, MLS1 and MLS2.

The [C# trial](../managed/Trials/Comparison.cs) shares [source and target arrays](../managed/Trials/Scenarios.cs), fixed rectangular boundaries, double-precision triangle geometry, foldover checks and the inverse bilinear RGB8 renderer. The [Python driver](../benchmarks/compare_deformation.py) supplies the same distorted input bytes to all three methods, measures the exported forward maps and computes image scores. Source faces split from top left to bottom right. Mesh step and control spacing are 8 px unless specified. Positions use original pixel coordinates.

The harness deliberately measures diagnostic outputs that fail hard equality. A successful run means the experiment completed. Inspect hardPass for the 1e-7 px sample and protection gate. The separate PRD mean 0.1 px and maximum 0.5 px targets describe geometric quality. No diagnostic map is approved for Apply.

## Rigid fit and independent checks

[RigidMls.cs](../managed/Engine/RigidMls.cs) fits point correspondences. At query v use weights ‖pᵢ−v‖⁻²ᵅ. MLS1 uses α=1 and MLS2 uses α=2. Compute weighted centroids p̄, q̄ and the weighted dot and signed cross sums of centered source and target pairs. Normalize these two sums to obtain cosine and sine of the proper rotation R. Return q̄ + R(v−p̄). Exact source hits return their target directly. Reject undefined rotations with moment norm ≤1e-12 times source inertia.

Cache the relative source centroid, weight sum and inertia per interior vertex. Recompute target-dependent moments from offsets in canonical order. Stationary border anchors contribute to source moments only. Memory grows with vertices plus controls. Update work grows with their product. Only target edits reuse preparation. Cancellation checks occur before the update and per interior row. Preparation is synchronous.

- Continuous MLS passed translation, rotation and pin checks. Independent NumPy weighted SVD at 42 interior vertices per two-bow MLS configuration agreed within 1.1e-12 px. Mesh sampling introduces residuals at off-grid pins.
- Tests exercise exact identity, unchanged rerender after repeated edits, order reversal, border conflicts, inconsistent duplicates, invalid numbers, degenerate rotation, pre-cancellation and foldover rejection. All measured valid fixtures retained positive signed area. The lowest observed ratio was 0.303 on the MLS1 square.
- Border vertices always remain fixed. The standard MLS fit also uses 256 perimeter anchors spaced 8 px apart. An additional sensitivity run uses 32 spaced 64 px apart while retaining fixture endpoints. Equal point weights make anchor density important.

## Position and shape

For the [known sinusoidal distortion](poc-b.md), evaluate corrected positions at every distorted ideal pixel center. Off-curve statistics exclude bands within 16 ideal pixels of each target and the fixed border. Compute the Jacobian of the mesh correction composed with the analytic distortion. Strain is the larger absolute deviation of either singular value from one, reported at the 95th percentile over the same subset. A pure rotation or translation has zero strain. This separates shape change from positional error.

| Two bows and protected center | Max pin error px | Max between samples px | Off-curve mean / p95 / max px | Strain p95 |
|---|---:|---:|---:|---:|
| Biharmonic | 1.71e-13 | 0.0038 | 0.269 / 0.833 / 0.975 | 1.72% |
| MLS1 | 0.933 | 0.939 | 2.959 / 5.274 / 5.870 | 9.90% |
| MLS2 | 0.0186 | 0.0424 | 1.804 / 4.405 / 5.248 | 13.99% |

Stronger localization improved MLS pin accuracy but increased high-percentile strain. The 4 px mesh reduced MLS2 maximum pin error to 0.0037 px while its mean off-curve error remained 1.810 px. With 64 px border anchors on the original mesh, MLS2 mean off-curve error fell to 1.394 px. Four extra known traces reduced whole-field maximum errors to 0.044, 5.214 and 2.263 px respectively. The denser target layout changes the off-curve subset, so compare whole-field maxima across layouts.

| Held-out maximum error in px | Biharmonic | MLS1 | MLS2 |
|---|---:|---:|---:|
| Horizon | 0.0059 | 0.533 | 0.0434 |
| Horizon and vertical edge with central protection | 0.0227 | 0.819 | 0.0426 |
| Rotated square perimeter | 1.086 | 11.796 | 7.313 |

Curves and edges were checked every 0.5 px starting 0.25 px from each end. The square test requests a 9° clockwise rotation about (256,256) using only the four corners of a 160 px square. All solvers hit the corners. Their mean interior errors beyond 16 px from corners were 1.307, 7.770 and 3.010 px. Corresponding p95 strains were 5.16%, 17.77% and 23.39%. The MLS fits vary spatially, bending straight sides. Reducing border anchors to 32 lowered MLS perimeter maxima to 8.404 and 4.306 px. Even the best method showed visible bowing. The target orientation is known only inside the square.

### Protection failure between samples

The subsequent [conforming mesh trial](continuous-constraints.md) repeats the offset test and keeps the line stationary without widening protection. These results below describe the original regular-grid methods.

The asymmetric mixed case preserved y=256 exactly. Moving the stationary line halfway between mesh rows to y=252 exposed maximum drift of **0.01023 px biharmonic, 0.21870 px MLS1 and 0.00104 px MLS2**. Biharmonic sampled residuals stayed below 6e-14 px. Evaluation includes every vertical and diagonal crossing. On each affine segment the displacement norm attains a maximum at an endpoint.

The explicit strip trial constrained both rows y=248 and 256. All three measured zero drift at y=252. This freezes an entire 8 px band and can change other targets' surroundings. Keep this alternative diagnostic. For exact line protection, evaluate crossed edges and investigate independent constraints or conforming triangulation before accepting the map. Never expand protection implicitly.

## Photographic comparison

Local scikit-image astronaut, camera and brick fixtures, 512×512. Grayscale samples are replicated across RGB. Each pair below is PSNR in dB and SSIM against the undistorted original. The distortion generator uses cubic interpolation once. Every correction samples its immutable distorted input once.

| Image | Distorted | Biharmonic | MLS1 | MLS2 |
|---|---:|---:|---:|---:|
| Astronaut | 16.88 / .6174 | 33.58 / .9784 | 20.04 / .7338 | 23.28 / .8351 |
| Camera | 18.61 / .6026 | 33.71 / .9650 | 21.63 / .6893 | 24.32 / .7980 |
| Brick | 23.88 / .8424 | 43.29 / .9957 | 27.07 / .9097 | 29.44 / .9404 |

The MLS error panels show broad bands of residual displacement between traces. With four extra known traces, astronaut PSNR rose to 40.58, 21.85 and 26.82 dB respectively. These scores combine geometric recovery and interpolation. Three images share one smooth distortion, which favors smooth propagation. Test genuine photographic corrections and other distortion families before choosing a production method.

## CPU costs

Windows 11 x64, i7-9700, 31.8 GiB usable, .NET 9.0.23 Release, CSparse 4.4.1. Each row runs in a fresh process with tiered compilation disabled. Cold preparation includes first-use costs. After one warm-up, 30 target edits ramp to full strength. Measure geometry and bilinear rendering separately on the synthetic RGB8 fixture. Timings in ms. Update includes mapping and triangle checks. Biharmonic also verifies its linear system and hard samples. Independent diagnostic scoring and file I/O occur outside timings. Peak working set includes runtime and buffers through the timed loop. Treat small differences as noise.

| Fixture / method | Prepare | Update median / p95 | Render median | Peak MiB |
|---|---:|---:|---:|---:|
| Two bows · biharmonic | 156.2 | 2.23 / 2.75 | 13.14 | 87.2 |
| Two bows · MLS1 | 31.8 | 3.57 / 3.73 | 12.89 | 39.1 |
| Two bows · MLS2 | 32.9 | 3.73 / 4.03 | 12.41 | 39.1 |
| 4 px grid · biharmonic | 1100.3 | 11.05 / 11.44 | 14.97 | 179.5 |
| 4 px grid · MLS1 | 59.4 | 14.00 / 14.69 | 14.11 | 42.5 |
| 4 px grid · MLS2 | 66.6 | 14.85 / 15.62 | 14.04 | 42.4 |
| Extra traces · biharmonic | 150.7 | 2.20 / 2.82 | 12.94 | 87.7 |
| Extra traces · MLS1 | 34.8 | 7.30 / 7.95 | 12.52 | 39.4 |
| Extra traces · MLS2 | 37.5 | 7.81 / 8.23 | 12.46 | 39.3 |

The single horizon took 2.22, 1.48 and 1.64 ms median per geometry update. Four square corners took 2.31, 0.58 and 0.64 ms. Consider sparse-control MLS for further research only where geometric quality permits it. These runs do not establish 45 MP performance, UI latency, host behavior, or .NET 10 compatibility.
