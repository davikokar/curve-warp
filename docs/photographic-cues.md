# PoC B · Alternative shape models and photographic cues

14 December 2026 · [PRD](prd.md) FR-BIND-009/010, FR-DEF-020/023/024/026/028/037, FR-PROT-003, NFR-QUAL-001 through 005

**Keep the source biharmonic model as the default.** The strongest additional evidence came from long edges on a masonry photograph. Treating them as originally straight helped all six distortions of that image. The same assumption removed intended curvature on a synthetic pattern. A count of coherent edges cannot establish the photographer's intent.

## Reproduce

Use the [PoC B Release environment](poc-b.md) and run from the repository root.

```powershell
dotnet managed/Trials/bin/Release/net9.0/CurveWarp.Trials.dll bezier test
python benchmarks/photographic_cues.py
python benchmarks/binding_history.py
```

The [Python driver](../benchmarks/photographic_cues.py) saves results.json, RGB8 and geometry buffers, bows.png and oblique.png under an ignored build/cues-* directory. Panel columns show distorted input, baseline and the horizontal edge prior. Row two illustrates a failure on intentionally curved stripes. The [C# trial](../managed/Trials/ShapeTrial.cs) receives distorted buffers and the same two source and target curves for every profile within a direction. Only the scoring harness has clean references and the analytic deformation.

## Which shape assumptions helped?

Repeat the [previous ambiguity experiment](shape-preservation.md) at 512 × 512 with an 8 px mesh, straight protection at y = 256, and targets at 128 and 384. Each direction has three different ground truths that agree at all constraints. Use vertical and oblique displacements on astronaut, camera, brick and a 90° rotation of brick called wall. The two brick orientations test directional sensitivity on the same content. Add regular horizontal stripes and stripes that already curve by up to 5 px before distortion. Five models × six distortions × six inputs give 180 renders.

Each entry below gives mean off-curve inverse error in pixels and mean per-image PSNR in dB. Average over both directions and the four photo orientations, excluding synthetic stripes. Off-curve samples exclude 16 px around borders, targets and the guard. Higher PSNR and lower error are better.

| Model | Smooth | Narrow | Skewed |
|---|---:|---:|---:|
| Source bending | 0.265 / 35.77 | 2.094 / 24.09 | 1.086 / 28.17 |
| Added membrane tension | 0.344 / 34.56 | 1.911 / 24.55 | 1.174 / 27.75 |
| Displacement screening | 0.985 / 28.68 | 1.267 / 26.64 | 1.494 / 26.33 |
| Contrast-weighted tension | 0.351 / 34.10 | 1.923 / 24.58 | 1.153 / 27.74 |
| Horizontal edge tracks | 0.246 / 36.41 | 1.989 / 24.46 | 0.972 / 29.20 |

Screening reduced narrow-profile mean error by 40% and improved mean SSIM from .8174 to .8805. Its preference for little motion away from a constraint was harmful on the smooth profile. Contrast produced little advantage over uniform tension. High local contrast can represent texture, a boundary or part of a moving object.

### Evidence from straight and curved features

The edge detector accepted 19–21 tracks on wall and 31 on each stripe pattern. On the other three photo inputs, all 18 fields exactly matched the baseline through the insufficient-evidence fallback. The photo gains above therefore come from **one orientation of one scene**.

| Wall fixture | Off-curve px, baseline → edges | PSNR dB | SSIM |
|---|---:|---:|---:|
| Vertical smooth | .255 → .177 | 35.86 → 38.38 | .9829 → .9888 |
| Vertical narrow | 1.998 → 1.571 | 23.10 → 24.63 | .8000 → .8431 |
| Vertical skewed | 1.033 → .594 | 27.57 → 31.73 | .9031 → .9557 |
| Oblique smooth | .275 → .200 | 35.72 → 38.29 | .9817 → .9879 |
| Oblique narrow | 2.190 → 1.773 | 22.87 → 24.29 | .7866 → .8292 |
| Oblique skewed | 1.139 → .662 | 27.29 → 31.34 | .8965 → .9510 |

The wall's vertical skewed p95 residual stretch fell from 3.70% to 2.41%. Oblique narrow maximum inverse error increased from 5.37 to 6.06 px despite better mean recovery. Stretch uses the [previous Jacobian definition](shape-preservation.md).

On smooth vertical distortion the straight stripe score rose from 32.25 to 36.70 dB. The naturally curved version fell from 32.24 to 20.58 dB, with mean off-curve error rising from .255 to 1.325 px. The comparison panel shows the flattening. Both patterns supplied equally many tracks. Keep this assumption explicit and test with more architectural photographs, slanted lines, occlusion and genuinely curved structures before considering wider use.

## Implementation and invariants

[ShapePrior](../managed/Engine/ShapePrior.cs) builds one fixed preference before editing. The [session](../managed/Engine/BezierSession.cs) checks dimensions and permits these alternatives only with the source metric. Packed RGB8 is read once. The contrast table or edge samples survive independently of the input array. Cue extraction is synchronous. It uses the weighted channel sum (54R + 183G + 19B)/256 on encoded values without profile conversion. No cues are inferred from a rendered preview.

For one displacement component d and nominal spacing h, the [assembler](../managed/Engine/BendingSystem.cs) starts with h² KᵀM⁻¹K. The alternatives add the following terms to the quadratic energy. Pixel constants are experimental and uncalibrated at other resolutions.

- **Membrane** adds h² dᵀKd / 64². It penalizes displacement gradients including rotations.
- **Screened** adds h² dᵀMd / 48⁴ using lumped vertex mass M. It directly penalizes moving pixels far from their source position.
- **Contrast** weights each membrane triangle by (4 + local contrast)/(4 + global contrast), clipped to [.25, 4]. Contrast is the sum of absolute backward luma differences capped at 64. An integral image evaluates a clipped 24 × 24 neighborhood at the centroid.
- **Edges** adds (0.01 h² / 64) Σ(Bᵢd − a eᵢ)² + 0.05 a². Bᵢ is a barycentric sample on the observed edge. eᵢ is its signed vertical offset to the estimated straight chord. A single extra unknown a per component lets the hard requests determine the magnitude and direction of the common correction. At rest a and d are zero. The observations are soft and can disagree with the requested geometry.

The detector requires width divisible by 32. It follows same-sign peaks of the vertical derivative of 32 strip means, using a 10-level minimum, subpixel peak interpolation, nearest matching within .22 strip widths and ≤.8 px RMS second difference. Require all strips, distinct end peaks and at least three accepted tracks. Extrapolate the first and last samples by half a strip to estimate each chord while retaining tilt. Missing support leaves the original system unchanged. These tests do not establish that the tracks represent straight objects.

Each prior preserves a fixed positive definite quadratic problem with homogeneous boundary and protection pins. The amplitude ridge keeps the additional degree of freedom determined. The [binding argument](binding-history.md) still applies because the objective is fixed and each new equation is already satisfied at bind. The equality solver still orders moving equations by source position, checks all samples, validates full curves and rejects foldovers. No model switching or reweighting between binds is assumed.

## Verification and performance

- All 78 managed trial processes compared exact final triangle sequences for joint, forward and reverse histories. Binds kept the accepted map and pattern bytes. Twenty target updates reused the prepared factor and returned to the same triangles. A 0.0001 px first edit moved vertices by at most 0.000107 px.
- Maximum measured moving-curve error at stage endpoints was .00985 px. The straight protected line drifted by ≤6.36e-14 px. The smallest final area ratio exceeded .841. Separate three-stage tests exercised all four alternatives with curved protection, local refinement, reversed guides, original and preview binding, zero motion at rest, input array mutation, restoration and failed edits.
- SciPy rebuilt the augmented systems independently on the vertical smooth wall fixture using the exported triangles and, for the edge model, detected observations. The largest component discrepancy against direct constrained solutions was below 1.28e-11 px. This cross-check covers the solver and assembly. Track detection is assessed by the image fixtures. All 180 renders matched independently rounded bilinear samples of the distorted input at exported inverse coordinates.

Windows 11 x64, i7-9700, SDK 9.0.321, runtime 9.0.23, CSparse 4.4.1, Release with tiered compilation disabled. Times in ms are medians of process values. Each process reports a cold first edit, the median and p95 of 20 cached edits, and median pattern render. Image-independent models ran once per direction and reused the geometry for every input. Image priors ran once per distorted image. Cue time includes first-call overhead and excludes file reads. Peak working set includes the runtime and history tests before photo export.

| Model | Processes | Cue | Cold edit | Cached median / p95 | Render | Peak MiB median |
|---|---:|---:|---:|---:|---:|---:|
| Source bending | 2 | — | 183 | 2.17 / 2.78 | 12.56 | 69.7 |
| Membrane | 2 | — | 185 | 2.12 / 2.54 | 12.50 | 71.5 |
| Screened | 2 | — | 186 | 2.10 / 2.49 | 12.48 | 71.8 |
| Contrast | 36 | 2.78 | 185 | 2.16 / 2.38 | 12.53 | 75.7 |
| Tracks active | 18 | 9.49 | 186 | 2.21 / 2.51 | 12.57 | 79.2 |
| Tracks fallback | 18 | 5.75 | 184 | 2.13 / 2.45 | 12.71 | 78.3 |

The additional terms retained roughly 2 ms cached updates. Small timing differences are inconclusive. Full-resolution memory, arbitrary orientation, cue reliability and host behavior remain unverified.
