# PoC B · Continuous biharmonic constraints

14 December 2026 · [PRD](prd.md) TI-008 through TI-012, FR-DEF-020/023/024/026/030/037/038/042, FR-PROT-003, NFR-QUAL-001/003/006/023/024/027, AC-007/008/009/016/023

**Use a conforming mesh for the next polyline experiments.** The offset protection line stayed fixed to floating-point precision while the image could move immediately beside it. Forcing an 8 px band to remain stationary gave substantially worse reconstruction. Continuous enforcement improved geometric guarantees and cached solve times. The sampled method retained a small advantage in photo scores on the tested smooth distortions.

## Reproduce

Follow [PoC B setup and Release build](poc-b.md). Run `python benchmarks/continuous_constraints.py` from the repository root. The [driver](../benchmarks/continuous_constraints.py) runs the [C# checks](../managed/Trials/ContinuousTrial.cs), starts a new process per configuration and writes results.json, quality.png and local mesh and RGB fixtures to a fresh ignored build/continuous-* directory. For fast geometry tests alone run `dotnet managed/Trials/bin/Release/net9.0/CurveWarp.Trials.dll continuous test`.

Windows 11 x64, Intel i7-9700, 31.8 GiB usable, SDK 9.0.321, runtime 9.0.23, CSparse 4.4.1. Release CPU tests with tiered compilation disabled. Same Python, SciPy and scikit-image setup as [the MLS comparison](rigid-mls.md). No Photoshop or display dependency.

## Why the original constraints drifted

The regular-grid mapping interpolates displacement affinely within each triangle. A straight trace between two samples can cross a diagonal, allowing a change of slope. Exact samples alone do not bound intermediate motion. On the full-width horizontal line y=252 between rows 248 and 256, enforcing zero motion at every vertical crossing would require opposite displacements on the two rows. Enforcing the diagonal crossings too would require those displacements to be constant across the width. The fixed boundary then forces both rows to zero. Simply adding more equations on that grid would freeze the band and introduce redundant constraints.

[PreparedPolylineWarp](../managed/Engine/PreparedPolylineWarp.cs) takes independent arrays of moving and protected source polylines in original pixel units. Only moving curves receive target arrays, with one target per original knot in the same order. A pair of corresponding straight segments shares a linear parameter. A protection curve prescribes zero displacement. Geometry is captured during construction. Reuse preparation only for target changes. The [original PreparedWarp](../managed/Engine/Deformation.cs) still treats points independently and cannot infer curve connectivity.

1. Split at shared endpoints, crossings and overlap boundaries. Add knots to limit chord lengths to 1.1 times the requested grid step. Coincidence and shared target checks use 1e-9 px. Conflicting destinations, nonfinite inputs, moving fixed borders and collapsed source segments fail.
2. Build a [source triangulation](../managed/Engine/ConformingMesh.cs) by incremental Delaunay insertion inside the fixed rectangle. Omit background grid points closer than 0.55 steps to a trace knot. Require positive areas, area coverage, edge incidence and use of every vertex. Verify that **each source segment is a chain of actual triangle edges**. Bisect missing subedges and rebuild for up to six retries. Reject unresolved geometry.
3. Prescribe the interpolated displacement at every chain vertex, including both ends of every subedge. At an intersection all incident targets must agree. Every subedge maps affinely. The Euclidean norm of the affine error is convex, so it cannot exceed the greater endpoint error. Check every endpoint against the original requested correspondence at 1e-7 px. Dense probes independently check the implementation.
4. Reject nonfinite maps, inversions and destination area ratios ≤1e-6. Use the existing inverse triangle RGB8 renderer from the immutable original. A failed solve returns no map and cannot modify a prior result. A preparation or update checks cancellation between stages. Factorization and individual triangular solves remain synchronous.

### Energy and validation

[BendingSystem](../managed/Engine/BendingSystem.cs) builds the linear finite-element stiffness K using half-cotangents and diagonal mass M from one third of each incident triangle area. As in the uniform trial, eliminate the stationary perimeter before forming Q = h² Kᵀ M⁻¹ K. The constant h² sets the numerical scale. Keep contributions from **all interior rows**, including constrained vertices. With free indices F and prescribed interior indices P solve Q_FF D_F = −Q_FP D_P for X and Y.

With a connected rectangular mesh and fixed perimeter the stiffness energy vanishes only for the zero field. Positive triangle areas give positive masses. Hence the interior stiffness, the squared energy matrix and its free principal submatrix are positive definite. Only this reduced formulation uses cached sparse Cholesky. The indefinite sampled system keeps sparse LU. A preliminary reduced LU run on the mixed fixture took 191.9 ms preparation, 1.78 ms median update and 89.7 MiB peak. Cholesky reduced all three measures in the recorded run below.

For every continuous photo configuration Python reconstructs the mesh from triangle pairs, checks continuity at shared vertices, orientation, area and border values, identifies pins from the analytic fixture polylines, forms stiffness independently using basis gradients and solves in SciPy. Maximum absolute difference over interior displacement components was 7.24e-11 px across the five meshes. This checks the numerical solution on the exported mesh. It does not certify arbitrary triangulation inputs.

## Geometry results

The original asymmetric horizon and vertical edge trial protects y=252. Maximum errors in px on a 512×512 image with nominal 8 px mesh spacing follow. Protection probes use 0.125 px spacing and include the original diagonal crossings. Correction probes divide each input segment into 64 intervals.

| Method | Protection drift | Error along moving polylines | Largest motion 1 px above line | Minimum signed area ratio |
|---|---:|---:|---:|---:|
| Independent samples | 0.010231 | 0.008476 | 0.08464 | 0.85527 |
| Both neighboring rows pinned | 0 | 0.008315 | 0 | 0.84500 |
| Conforming mesh | 2.84e-14 | 8.04e-14 | 0.09448 | 0.85597 |

Across all continuous configurations maximum measured moving-polyline error was 1.14e-13 px. The protected y=252.5 line runs through actual pixel centers. All 1,536 channel samples on that row were byte-identical in each of the three RGB8 photographs and the synthetic pattern. No pixel mask or output patch was used.

Additional tests exercise 16 sloped lines, a bent partial protection path, translated and stretched crossings, incompatible intersections and overlap, repeated target changes, source array mutation, reordering, identity, cancellation before work, invalid numbers and target collapse. Tests deliberately keep the asymmetric case separate from symmetric bows.

## Photographic quality

The original [two-bow and extra-trace fixtures](poc-b.md) are unchanged. For shifted protection, split the image at y=252 or 252.5. Use a positive sine half-wave above and a negative half-wave below, each scaled by 12 times its height divided by 256 and multiplied by sin(πx/512). This keeps the first derivative continuous at the stationary line. Apply cubic sampling once to construct each distorted input. All three methods use the same encoded RGB8 input and one bilinear correction.

| Protected pixel row, y=252.5 | Field mean / max px | Astronaut PSNR / SSIM | Camera PSNR / SSIM | Brick PSNR / SSIM |
|---|---:|---:|---:|---:|
| Independent samples | 0.205 / 0.994 | 33.72 / .97843 | 33.76 / .96567 | 43.22 / .99565 |
| Fixed band | 0.978 / 3.782 | 24.32 / .87132 | 25.27 / .82828 | 32.22 / .96616 |
| Continuous | 0.206 / 1.008 | 33.64 / .97818 | 33.69 / .96535 | 43.14 / .99559 |

The quality panel shows those three columns and the mean absolute channel error amplified sixfold below each reconstruction. The fixed band changes the visible geometry away from protection. Across 15 matched photo comparisons, continuous PSNR was within 0.10 dB below the sampled score. Retaining more background points by reducing the exclusion distance from 0.85 to 0.55 steps lowered mean field error on the original two bows from 0.20675 to 0.20580 px.

An exact polyline is still an approximation of the underlying photographic feature. With the original 8 px trace spacing, the true sinusoid deviated from the requested straight line after correction by up to 0.00373 px. Halving mesh spacing without adding trace information left 0.00369 px. Extra known traces reduced maximum whole-field error from 0.994 to 0.051 px. The smooth fixtures do not cover arbitrary lens distortion, sharp architectural corners or real tracing uncertainty.

## Measured cost

One cold preparation including first-use costs, one warm-up, 30 target changes from the original, full map validation and separate bilinear rendering of the 512×512 synthetic pattern. Milliseconds below. Peak is process working set through the timed loop. Independent scoring and file I/O are excluded. Small differences are timing noise.

| Geometry / method | Vertices | Prepare | Update median / p95 | Render median | Peak MiB |
|---|---:|---:|---:|---:|---:|
| Mixed sampled | 4225 | 162.1 | 2.15 / 2.38 | 12.00 | 76.2 |
| Mixed continuous | 4145 | 132.9 | 1.43 / 1.67 | 12.48 | 63.0 |
| Two bows sampled | 4225 | 146.1 | 2.11 / 2.41 | 12.42 | 76.8 |
| Two bows continuous | 4199 | 136.0 | 1.50 / 1.76 | 12.78 | 63.0 |
| Extra traces sampled | 4225 | 138.4 | 2.13 / 2.60 | 12.30 | 76.5 |
| Extra traces continuous | 4175 | 143.2 | 1.37 / 1.53 | 12.73 | 62.1 |
| 4 px sampled | 16641 | 1231.9 | 11.64 / 12.03 | 14.29 | 202.2 |
| 4 px continuous | 16617 | 344.2 | 8.50 / 9.51 | 14.87 | 91.9 |

The fine continuous case met the provisional 10 ms geometry allocation in this run. Rendering remains larger than a geometry update. Neither the timings nor the small RGB8 buffers establish full-resolution performance.

## Remaining limits

- The polyline API covers linear segments. The [subsequent cubic and binding trial](bezier-binding.md) adds approximation bounds and preserves the accepted mapping at bind.
- Complete square background cells only. Triangulation uses double-precision predicates and rejects small or unresolved faces. Highly clustered, near-collinear or acute intersections need robustness testing. Segment intersection and vertex searches need scaling tests before large edits.
- The evidence covers interior polylines, fixed rectangular boundaries and selected pixel centers. No claim about alpha, ICC, RGB16, arbitrary masks, Photoshop, .NET 10 or interactive scheduling.
