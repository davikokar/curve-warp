# PoC B · Cubic Bézier constraints and additional binding

> Historical experiment. The [binding history trial](binding-history.md) supersedes the staged solver described below. The commands and code links now exercise the fixed-domain implementation.

14 December 2026 · [PRD](prd.md) FR-CURVE-003/014, FR-BIND-001/002/009/010, FR-DEF-020/023/024/026/028/037, FR-PROT-003, NFR-QUAL-001 through 004 and 023/024, AC-001/007/008/009/016/018/023

**Binding an additional curve preserved the entire accepted map and all tested RGB8 pixels.** The first edit also scaled with the requested motion. The conforming solver enforces its chords continuously. True cubic protection has a small, bounded residual. A second limitation is that the final field can depend on binding history.

## Run and inspect

Use the [PoC B Release build](poc-b.md). Run `dotnet managed/Trials/bin/Release/net9.0/CurveWarp.Trials.dll bezier test` for geometry checks or `python benchmarks/bezier_binding.py` for these checks and all three photo trials. The [driver](../benchmarks/bezier_binding.py) creates an ignored build/bezier-* directory containing results.json, quality.png, inverse coordinates and local RGB8 buffers. In the panel, columns show joint, original-view and preview-view binding. The lower row shows absolute mean channel error multiplied by six.

[Geometry](../managed/Engine/Cubic.cs) · [Session](../managed/Engine/BezierSession.cs) · [Inverse lookup](../managed/Engine/InverseIndex.cs) · [C# experiments](../managed/Trials/BezierTrial.cs)

## Binding and editing contract

- The single-writer session takes image dimensions, mesh spacing and optional protected paths. Paths consist of connected cubics in image pixels, each with two endpoints and two handles. A straight segment uses handles at one and two thirds. The prototype requires source control hulls inside the image. Cubic values are copied. Unbound geometry lives outside the solver.
- Bind returns a session-local curve ID. On the original, S(t) = C(t) and T(t) = F(C(t)). In preview, S(t) = F⁻¹(C(t)) and T(t) = C(t). F is the immutable accepted mapping at bind. Evaluate the mapped path pointwise because mapping four control points does not generally reproduce the mapped curve. Validate preview round trips before accepting the binding. The inverse checks shared-face agreement and rejects missing or ambiguous hits.
- Bind retains the same Current object without a solve. SetTarget supplies absolute destination cubics. SetOffset supplies cubic displacements relative to the target at bind, including when the initial mapped path is not cubic. Both require the original segment count and parameter orientation. The source is immutable. Returning all targets to their values at the latest bind restores that exact mapping.
- Let B be the accepted map at the last bind. For each edit solve one common conforming correction G from the targets at that bind to all requested targets, including stationary constraints. The new forward map is G ∘ B. Repeated edits replace G. They never accumulate render results or append a layer per frame. A subsequent bind freezes the result as a new B. Reuse the factorization only for an identical source knot layout.
- The renderer rasterizes the latest correction, then applies earlier inverse maps in reverse order. A spatial index and render-local last-face cache accelerate point lookup. Bilinear sampling occurs once at the resulting original position. Only the original RGB8 buffer is needed. Each mesh rejects foldovers. Products of minimum signed area ratios give a conservative lower bound for compositions. Reject a bound ≤1e-6.
- A rejected draft leaves the accepted geometry and targets unchanged. Cancellation is checked before binding, during subdivision and solve stages and before publication. Building an inverse index or factorization is synchronous. This is a numerical session trial without UI, persistence or host integration.

## Continuous error budget

A source and target share dyadic parameter intervals from de Casteljau subdivision. Each source chord is embedded using the [continuous polyline engine](continuous-constraints.md). Subtract the linear chord expressed as a cubic from its cubic segment. The convex hull of the resulting control vectors bounds the same-parameter error, including changes parallel to the chord. Subdivide the requested displacement as well. This catches S-curves whose midpoint lies on the chord.

For a projected source, bound the variation of the mapping displacement around each subinterval midpoint by its Lipschitz constant times a control-hull radius. Recursively tighten the estimate when needed. The Lipschitz constant for a single mesh displacement is the maximum spectral norm of its per-face displacement gradient. For a composition use the product of one plus each constant, minus one.

With L the new displacement slope, e the prior position bound, s the source chord bound and d the displacement chord bound, the next position error is bounded by

```text
(1 + L) e + L s + d + 1e-7 px
```

The first term transports existing error. The second bounds the difference in displacement between the source curve and its chord. The last two terms cover target correspondence interpolation and polyline acceptance tolerance. This estimate is conservative and uses double precision. It is not an interval-arithmetic proof of rounding error. The solver rejects over-budget candidates. Defaults are 0.05 px for moving curves and 0.002 px for protection. Exact stationary chords do not imply zero motion everywhere on a nonlinear cubic.

### Synthetic evidence

For a 192×160 S-curve with a bent protection curve, maximum errors were measured at 1,010 positions per segment. Knot counts include both paths before mesh insertion.

| Moving / protection budget px | Knots | Moving max / bound px | Protection max / bound px |
|---|---:|---:|---:|
| 0.05 / 0.002 | 444 | 0.008297 / 0.01458 | 0.0000707 / 0.0001863 |
| 0.01 / 0.00025 | 1066 | 0.001628 / 0.00294 | 0.00000799 / 0.0000253 |

After binding in preview, a 0.0001 px change to two handles moved the field by at most 0.00007483 px over every pixel center. Binding again on the original and editing an older target passed the accumulated bounds. Checks cover de Casteljau splitting, source array mutation, exact initial identity, unchanged binds, inverse queries, repeated edits, edited-order equivalence within one frozen frame, incompatible and compatible crossings, protected-path rejection, nonfinite controls, a folded draft and pre-cancellation.

## Matched photographic results

Use the same 512×512 distorted astronaut, camera and brick fixtures as [PoC B](poc-b.md), with two opposing bows and a protected horizontal centerline. The original sine traces are approximated by eight cubic Hermite segments each. Compare three workflows.

1. **Joint.** Bind both before editing and straighten both.
2. **Original.** Correct the upper bow, bind the lower one on the original, then straighten it.
3. **Preview.** Correct the upper bow, fit 32 cubics through samples of the now-visible lower feature, bind those in preview, then straighten it.

The initial preview experiment reused the original trace after it had moved. That produced 4.14 px maximum field error. The corrected fixture samples the accepted visible feature at four parameters per segment. Its recovered original position differed by at most 0.001314 px from the 32-segment reference. Binding round-trip error was at most 8.04e-14 px.

| Workflow | Max cubic error / bound px | Field mean / max px | Astronaut PSNR / SSIM | Camera PSNR / SSIM | Brick PSNR / SSIM |
|---|---:|---:|---:|---:|---:|
| Joint | 0.00376 / 0.00556 | 0.206 / 0.994 | 33.49 / .9781 | 33.61 / .9646 | 43.20 / .9956 |
| Original | 0.00376 / 0.01096 | 0.178 / 0.923 | 34.55 / .9816 | 34.47 / .9709 | 44.02 / .9963 |
| Preview | 0.00376 / 0.00608 | 0.178 / 0.922 | 34.55 / .9816 | 34.47 / .9709 | 44.02 / .9963 |

Straight protection drift was ≤6.36e-14 px. All nine final images matched SciPy bilinear sampling from the distorted original at the exported inverse coordinates with zero differing rounded samples. The independent sampler verifies the rendering path. Forward-to-inverse round trips across the whole fixture had ≤1.28e-13 px error. All three photographs remained byte-identical across additional binding in both views.

### CPU and memory

Windows 11 x64, i7-9700, 31.8 GiB usable RAM, SDK 9.0.321, runtime 9.0.23, Release, tiered compilation disabled. One fresh process per workflow, 8 px nominal spacing, 195 source knots and 30 repeated lower-target updates with zero factor rebuilds during that sequence. Render times use the synthetic RGB8 pattern. Peak working set was recorded before full-field and photo scoring. Times in milliseconds.

| Workflow | Additional bind | First lower edit | Cached median / p95 | Render median | Peak MiB |
|---|---:|---:|---:|---:|---:|
| Joint | — | 4.28 | 1.84 / 2.26 | 13.10 | 62.9 |
| Original | 0.026 | 51.35 | 1.71 / 2.64 | 22.01 | 67.5 |
| Preview | 5.85 | 48.95 | 1.69 / 1.97 | 22.59 | 67.7 |

First lower edit includes new preparation after an additional bind. The joint case already has a reusable factor. Preview bind includes first inverse-index construction. Original bind defers mapped-curve evaluation. Rendering a second stage adds about 9 ms here. This workload cannot establish full-resolution frame rates.

## Decision and open issues

Retain the frozen-map approach for no-jump trials. The final inverse fields for original and preview binding differed by 0.000210 px mean and 0.00191 px maximum. The joint and original-view sequences differed by 0.0371 px mean and **0.1896 px maximum** despite the same original target requests. Geometry depends on the intermediate binding state. FR-DEF-023 remains open across binding histories. The improved photo scores in this one distortion do not establish that staging is generally preferable.

Each edited binding stage retains a mapping and increases inverse traversal cost. Conservative bounds can accumulate until an edit is rejected. Test longer sequences, remeshing during large handle edits, steep or closely spaced cubics, curved mask boundaries, and an order-independent formulation. Exact nonlinear protection and production color, depth, UI and host behavior remain unverified.
