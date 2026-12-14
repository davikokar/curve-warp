# PoC B · Off-curve shape and deterministic refinement

14 December 2026 · [PRD](prd.md) FR-DEF-020/023/024/026/028/037, FR-PROT-003, FR-BIND-009/010, NFR-QUAL-001 through 004

**Keep the original-coordinate biharmonic solve as the default.** Measuring bending on corrected triangles improved smooth-bow recovery, but cost about ten times as much per edit and worsened the skewed case. Local refinement improved curve accuracy at about one third of the uniform fine mesh update cost. Neither refinement strategy resolved the ambiguity between sparse traces.

## Reproduce

Use the [PoC B Release setup](poc-b.md) and run from the root.

```powershell
dotnet managed/Trials/bin/Release/net9.0/CurveWarp.Trials.dll bezier test
python benchmarks/shape_preservation.py
python benchmarks/binding_history.py
```

The [driver](../benchmarks/shape_preservation.py) and [managed trial](../managed/Trials/ShapeTrial.cs) write local buffers, triangle pairs, inverse coordinates, results.json and comparison panels bows.png and oblique.png under ignored build/shape-*. Panel rows show smooth, narrow and skewed profiles. Columns show distorted input, source metric and corrected metric. The other two commands cover adverse geometry, curved protection and the previous six-stage baseline.

## Two changes tested independently

### Fixed local refinement

Pass optional original-space cubic guides to [BezierSession](../managed/Engine/BezierSession.cs) at construction. The [refinement plan](../managed/Engine/Refinement.cs) recursively splits each cubic until its controls lie within half a base cell of the first endpoint. Mark that endpoint's cell and a two-cell halo in both axes. Take the union without relying on input order. Keep half-step grid sites in marked cells and along their edges, then run the existing deterministic triangulation and protection edge checks. Require even base spacing. Monotone segments gain half-step equations in marked regions. Nonmonotone segments retain the parameter fallback and continuous validation.

The experiment knows the two source traces before editing and uses them as guides. They apply no motion. A later bind cannot alter the mesh. Unknown future traces outside these bands may still exceed the error budget. Changing the guide set requires a new domain. Automatic remeshing mid-drag remains open.

An oblique 4 px trial initially folded because a crossing almost coincided with an interior cubic join. Keep each join and skip regular crossings closer than 0.45 local pitches along the dominant axis. Applying that rule at outer endpoints broke an existing compatible crossing test, so only interior joins receive this clearance. Every accepted edit still checks entire curves. This spacing heuristic does not diagnose all near dependencies.

### Corrected metric

The [default solver](binding-history.md) minimizes a single quadratic energy on original triangles. The optional `correctedMetric` experiment keeps the same source samples, topology and constraint matrix C. It evaluates the bending operator Q(d) on vertices displaced by d. This treats the displacement as a field over corrected positions, where its negative describes the inverse displacement.

1. Solve the source problem from the absolute requests at every edit. Retain the Cholesky factor of the source problem restricted to the nullspace of C.
2. [Apply](../managed/Engine/MetricBending.cs) the current stiffness, inverse lumped mass and stiffness again. Retain interior guard rows and omit perimeter rows. With the same scaling as the reference, this gives g = Q(d)d.
3. [Solve](../managed/Engine/ConstrainedBending.cs) the reference system with right-hand side g and homogeneous constraints to obtain correction z. Stop at maximum vertex correction ≤ 1e-7 px. Otherwise set the change to −z plus 0.1 times the previous change and add it to d. Start with zero previous change.
4. Reject invalid intermediate geometry, failure to converge within 40 evaluations, violated equations, folds and unresolved curve bounds. Publish only a fully checked field.

This is a fixed point of successive quadratic problems. It omits derivatives of Q with respect to d. There is no general nonlinear optimality, uniqueness or continuity guarantee. Starting from the same absolute source solution avoids dependence on prior iteration state. For the vertical fixture SciPy independently rebuilt mass and stiffness from the exported triangles, reconstructed Hermite edge constraints and solved the final frozen saddle system. Maximum vertex differences were below 4.7e-11 px for the source and 3.8e-8 px for the corrected metric.

## What can two curves determine?

On 512 × 512 images, let b = 2πy/512 and h = 12 sin(πx/512) f(b). The ideal-to-distorted map adds (0,h) or (0.45h,h). Profiles are sin(b), sin³(b) and sin(b) + 0.2 sin(2b). Within each direction they agree at y = 128 and 384, the stationary y = 256 line and the entire fixed perimeter. The same pair of eight-segment cubic Hermite traces therefore drives three different photographs of each scene.

The table compares 8 px meshes. Error is Euclidean distance between the rendered inverse lookup and the known ideal-to-distorted map. This differs from the forward error in the [earlier trial](binding-history.md). Off-curve measurements exclude a 16 px band around each target, guard and border. Stretch is the 95th percentile of the largest absolute departure of either singular value from one for the recovered photo mapping, estimated with pixel-center differences as inverse(J_truth) J_lookup. Each pair gives source then corrected.

| Direction and profile | Off-curve mean px | Full maximum px | Off-curve stretch | Astronaut PSNR dB |
|---|---:|---:|---:|---:|
| Vertical smooth | 0.255 / 0.174 | 0.871 / 0.354 | 1.68% / 0.90% | 33.59 / 37.46 |
| Vertical narrow | 1.998 / 1.973 | 4.910 / 4.279 | 9.12% / 9.44% | 22.62 / 22.54 |
| Vertical skewed | 1.033 / 1.272 | 2.068 / 2.744 | 3.70% / 4.78% | 26.34 / 24.83 |
| Oblique smooth | 0.275 / 0.192 | 0.946 / 0.396 | 1.75% / 0.95% | 32.78 / 35.33 |
| Oblique narrow | 2.190 / 2.163 | 5.367 / 4.693 | 9.59% / 9.92% | 22.09 / 22.11 |
| Oblique skewed | 1.139 / 1.397 | 2.286 / 3.018 | 3.92% / 5.04% | 25.65 / 24.19 |

Vertical smooth SSIM improved from .97840 to .98856 on astronaut, .96507 to .98062 on camera and .99567 to .99767 on brick. Skewed vertical SSIM fell on all three. The narrow case illustrates why mean distance alone can mislead. Stretch increased despite a small decrease in mean error. All 108 RGB8 outputs matched independent rounded SciPy bilinear sampling from the distorted originals. Inputs used cubic interpolation for the known distortion. This tests controlled recovery and single-pass rendering. Real edits still need photographic review.

## Accuracy, timing and memory

Vertical fixture, Windows 11 x64, i7-9700, .NET SDK 9.0.321, runtime 9.0.23, CSparse 4.4.1, Release, tiered compilation disabled. Fresh process per configuration. Cold time includes the first edit and JIT. Updates and RGB8 pattern renders are separate timings over 20 subsequent edits. Peak process working set includes history checks and precedes photo export. Curve error is the largest measured over 1,010 positions per cubic across both staged directions at stage endpoints.

| Metric and spacing | Vertices | Curve px | Smooth off-curve mean px | Cold ms | Update median / p95 ms | Render median ms | Peak MiB |
|---|---:|---:|---:|---:|---:|---:|---:|
| Source 8 | 4,225 | .004118 | .2552 | 186 | 2.02 / 2.54 | 12.93 | 73 |
| Source local | 6,351 | .001003 | .2549 | 216 | 3.46 / 3.70 | 13.66 | 98 |
| Source 4 | 16,641 | .001003 | .2548 | 430 | 10.23 / 11.09 | 15.23 | 220 |
| Corrected 8 | 4,225 | .004180 | .1743 | 210 | 22.15 / 33.84 | 13.29 | 76 |
| Corrected local | 6,351 | .001089 | .1785 | 259 | 37.60 / 39.87 | 13.84 | 89 |
| Corrected 4 | 16,641 | .001087 | .1751 | 563 | 143.63 / 152.00 | 16.17 | 244 |

The final corrected solves took 14 iterations. Local refinement also recovered a short arch where the coarse 4 px chord error was 0.05859 px. The coarse session rejected it without publication. A 2 px band reduced the measured error below 0.015 px.

All twelve configurations retained the same map and pattern bytes across binding. Joint, forward and reversed binding produced identical final triangles, including reversed guide order. A 0.0001 px offset perturbation after binding moved vertices by at most 0.000103 px. Returning after repeated edits reproduced the triangles without target-only refactorization. Minimum final area ratio exceeded 0.866. Straight protection drift stayed below 6.36e-14 px. A separate three-stage test covered curved protection under the 0.002 px budget, preview binding, restoration and rejection of an excessive edit.

## Next decision

Use local guides where a known feature needs resolution. Keep both solver and refinement settings fixed throughout an editing session. Switching metrics on release could visibly move the field. Before promoting the corrected metric, test additional real deformations, strong compression, irregular protected regions and convergence under tighter interaction budgets. A discriminating extra trace or explicit shape information is needed to distinguish the profiles used here.
