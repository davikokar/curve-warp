# PoC B · Binding history independence

14 December 2026 · [PRD](prd.md) FR-DEF-023, FR-BIND-001/002/009/010, FR-PROT-003, AC-007/008/009/016/018/023

**Four editing histories produced identical final forward coordinates, inverse coordinates and rendered RGB8 bytes.** Every bind retained the accepted map and all photo bytes, including binds on a deformed preview. These results cover fixed protection and equivalent original correspondences. Drawing a new approximation on a preview can change those correspondences.

## Why fix the domain?

The [earlier experiment](bezier-binding.md) minimized the next correction in the previous preview. Repeating its two-bow trial reproduced the 0.03713 px mean and 0.18958 px maximum inverse difference between joint and sequential editing. Even the same final targets could select different off-curve solutions. Rebuilding a conforming mesh around each new moving curve also changes the space in which bending is minimized and risks a jump on the next small edit.

The [session](../managed/Engine/BezierSession.cs) now fixes the original mesh, boundary and bending energy for the session. It builds the mesh lazily using image dimensions, spacing, tolerance and protected paths alone. Given the unique minimizer d of the positive definite constrained energy, an added equality C d = b with b measured on that same map leaves d feasible. Every competing field was already feasible before the bind. Thus d remains optimal. For a fixed independent constraint matrix, the solution varies linearly with the requested displacements. Near dependence can still amplify small edits.

- Bind stores the input cubics and their correspondence, leaves Current untouched and invalidates the cached factor. For original input p, the initial target is F(p). For preview input q, the source is F⁻¹(q) and the initial target is q. F is the immutable map at bind. An offset is relative to this initial target. Identical offsets from different starting shapes can encode different requests.
- Each edit solves absolute displacements from the original. Returning to the latest bind configuration restores its exact map. Captured maps support correspondence queries. Rendering performs one inverse lookup and one bilinear sample per pixel with no stack of image transformations.
- The [reduced system](../managed/Engine/ConstrainedBending.cs) sorts samples by original x and y, substitutes the largest remaining barycentric coefficient per independent equation, and factors ZᵀQZ with sparse Cholesky. Q is the existing interior stiffness and lumped mass bending energy with boundary and protection fixed. Z spans homogeneous feasible displacements. Reuse the factor and substitution rules for both coordinates and subsequent edits. Skip pivots below 1e-10 and check **every** requested sample to 1e-7 px after reconstruction. Reject conflicts, numerical failures, foldovers and unresolved continuous bounds before publishing an edit.
- For each segment, sample endpoints and dominant-axis grid crossings in source space by bisection. A 16-interval monotonicity check selects a parameter-spacing fallback for reversals. Sampling in compressed preview coordinates had caused a false conflict at a compatible crossing. The regression now accepts that crossing and rejects an incompatible one. The heuristic can still miss short reversals.
- Moving curves have a 0.05 px continuous error budget. Subdivide corresponding cubics together. Within a single affine face, bound the residual by its four control residuals. Else use the midpoint displacement difference, the residual control hull and a global displacement gradient bound, including inverse stretch for preview input. Reject unresolved intervals at depth 20. Stationary edges protect complete chords. For true cubics, bound drift by the maximum chord error times the displacement gradient norm plus 1e-7 px, within 0.002 px by default.
- To resolve small fixtures the initial spacing halves while even and above the shorter dimension divided by 64 times √(tolerance / 0.05). This gives 8 px for the photo fixture and 2 or 1 px for the 192 × 160 S-curve. Tightening tolerances can increase memory substantially.

## Repeat the experiment

Use the [Release build and environment](poc-b.md), then run from the repository root.

```powershell
python benchmarks/bezier_binding.py
python benchmarks/binding_history.py
```

The [six-stage trial](../managed/Trials/HistoryTrial.cs) uses a 512 × 512 domain, a stationary line at y = 256 and six bowed traces at nominal y = 128, 384, 64, 192, 320 and 448. Each original trace has eight cubic Hermite segments. Joint binds all six before editing. Forward, reverse and interleaved bind each just before editing in different orders. Preview fits 32 segments per trace against the visible feature. Each stage tests a tiny first edit, straightening, 30 target updates, a return to the same pixels and errors on all active curves. Joint can constrain unedited curves earlier, so intermediate maps can legitimately differ.

The [Python driver](../benchmarks/binding_history.py) writes results.json, quality.png, binary fields, mesh and RGB8 fixtures to an ignored build/history-* directory. It reconstructs stiffness from triangle basis gradients, computes independent Hermite samples and solves a SciPy Lagrange multiplier system including the protected line. Maximum joint displacement component difference across interior vertices was **6.42e-13 px or less**. All 15 final renders matched independent rounded SciPy bilinear samples of the original distorted buffers.

## Geometry and photographs

| History | Worst measured moving error across stages (px) | Largest field motion for 0.0001 px edit (px) | Final max inverse difference from joint (px) |
|---|---:|---:|---:|
| Joint | 0.01646 | 0.0001010 | 0 |
| Forward | 0.01042 | 0.0001022 | 0 |
| Reverse | 0.01063 | 0.0001010 | 0 |
| Interleaved | 0.01095 | 0.0001200 | 0 |
| Preview retrace | 0.00444 | 0.0001022 | 0.008383 |

Measure each cubic at 1,010 parameters after each stage and compare both final fields at every pixel center. The stationary line drifted by at most 5.69e-14 px. Final minimum triangle area ratios exceeded 0.871. Reversing two sequential original binds with horizontal and vertical motion and a curved guard also produced identical triangles. On the S-curve, moving and protected errors were 0.009904 and 0.00006072 px. Tightening budgets to 0.01 and 0.00025 px reduced these to 0.002553 and 0.00000647 px.

The preview fit recovered original positions within 0.00821 px of its 32-segment reference. Its mean inverse difference from joint was 0.00127 px. Rounding still changed 5,241 astronaut, 6,042 camera and 2,448 brick channel samples relative to joint after editing. This comparison includes trace approximation and different segment counts. All binds themselves changed zero samples.

| Matched original workflows | Mean / max field error (px) | Astronaut PSNR / SSIM | Camera PSNR / SSIM | Brick PSNR / SSIM |
|---|---:|---:|---:|---:|
| Two moving curves | 0.20513 / 0.97532 | 33.59 / .97840 | 33.70 / .96507 | 43.29 / .99567 |
| Six moving curves | 0.00844 / 0.04426 | 40.58 / .99330 | 40.39 / .98768 | 51.60 / .99892 |

The two-curve inverse discrepancy fell to zero. The earlier sequential result happened to recover this smooth distortion better (34.55 dB astronaut, 0.923 px worst field error). The earlier joint result scored 33.49 dB. History independence alone leaves substantial off-curve uncertainty. Additional known correspondences helped much more. These controlled distortions of three photographs cannot establish naturalness on arbitrary edits.

## CPU and memory

Windows 11 x64, i7-9700, SDK 9.0.321, runtime 9.0.23, CSparse 4.4.1, Release, tiered compilation disabled. Fresh process per history. Timings in ms. Stage six medians and update p95 use 30 edits and synthetic RGB8 renders. Peak working set includes runtime and fixtures through stage six.

| History | First edit at stages 2–6, range | Stage 6 update median / p95 | Stage 6 render median | Peak MiB |
|---|---:|---:|---:|---:|
| Joint | 2.81–3.11 | 2.88 / 3.13 | 12.55 | 82.3 |
| Forward | 15.43–23.72 | 2.92 / 3.58 | 12.84 | 81.4 |
| Reverse | 15.41–18.15 | 2.92 / 3.32 | 13.03 | 82.1 |
| Interleaved | 15.47–25.88 | 2.89 / 3.19 | 13.03 | 82.1 |
| Preview retrace | 17.19–20.86 | 3.99 / 4.46 | 12.88 | 78.2 |

Cold first edits took 183–196 ms including mesh construction and JIT. Joint prepared once and sequential modes prepared six times, with zero rebuilds during target-only drags. Forward median updates grew from 1.94 to 2.92 ms while median render stayed near 13 ms. The separate two-curve original-view trial took 0.26 ms to bind, 18.27 ms for the first lower edit and 14.06 ms to render versus the earlier 22.01 ms render.

## Decision and limits

Keep the fixed-domain approach for the next trial. Equivalence requires matching source samples and absolute requests, including correspondence parameterization. Arbitrary resplitting, changed protection, approximate preview retracing and near-dependent requests need further investigation. The fixed space can reject sharp curves that a refined mesh could represent. Investigate deterministic refinement with continuity checks before expanding support. Measure memory from retained bind maps and factor preparation with longer sessions and larger images. This headless RGB8 experiment establishes neither full-resolution throughput nor Photoshop behavior.
