# Curve Warp | Deformation algorithms

Revision 1.0 · 13 December 2026 · Experimental design for [Curve Warp](prd.md)

The first implementation should solve a shared constrained displacement field on a triangular grid. Compare rigid Moving Least Squares (MLS) using the same source features, target correspondences, renderer and error measures. Choose a production solver only after testing representative photographs.

## 1. Coordinate contract

Use double precision in original image pixels. The image domain extends from (0,0) to (W,H), with pixel centers at (i+0.5,j+0.5). X increases rightward, Y downward. Proposed positive angles rotate clockwise. Keep the screen transform separate. Include layer origin in document conversions. Define normalized positions as (x/W,y/H).

The forward map F(p) = p + D(p) sends original positions to preview positions. The renderer samples through its inverse. An ordinary binding on the preview at position q stores S = F⁻¹(q) and T = q. On the original it stores S = p and T = F(p). Verify the entire active mapping remains unchanged at bind, especially if mesh refinement or automatic influence changes the system. Preserve the previous solution until an edit if necessary.

## 2. Curve operations

The [current cubic trial](binding-history.md) fixes the mesh around protection at session creation. Moving samples impose barycentric equalities in original coordinates, ordered by source position. Eliminate independent equations and factor the reduced bending energy. Check every equality after solving. Bound the full cubic residual by de Casteljau subdivision, affine control hulls and per-triangle gradient norms. Protection chords remain stationary throughout their length. True cubic protection and moving correspondence have separate error budgets.

1. Store piecewise cubics and straight segments. Split a cubic with de Casteljau subdivision to preserve geometry. Maintain a source parameter for every correspondence across target edits.
2. Build a length lookup by adaptive subdivision. Measure tolerance in original pixels. Preserve user-specified reference positions and endpoints. Use independent, denser samples for acceptance.
3. For best fit, compute the centroid and covariance of uniform arc-length samples. The principal eigenvector gives line direction. Orient it consistently from start to end. For near-isotropic data require a reference direction. Reject degenerate coincident references.
4. Fixed-angle minimum squared placement uses a line through the centroid. For two references use their line. For relative rotation first fit, then rotate around the pivot. For partial edits preserve unselected portions outside the explicit transition.
5. Perpendicular projection sends p to c + u·((p−c)ᵀu) for unit direction u and line point c. Detect nonmonotone or collapsed progression. Offer proportional arc-length correspondence between oriented endpoints instead. A total-length option may conflict with pinned endpoints.
6. Apply Strength once to requested displacement. Effective destination = S + k(T−S), k in [0,2]. Reset fixes the curve in its original geometry. Disable removes its equations.

Magnetic and Fit to Edge should share the edge cost model. Compare local gradient strength, direction continuity and cursor distance inside the search radius. Keep pinned samples fixed. Show uncertainty when competing paths have similar costs. Simplify after tracing with a separately controlled geometric tolerance.

### Existing bindings · v0.5-M2

At bind, segment j occupies [j, j+1]. Insertion splits the editable cubic with de Casteljau and inserts its interpolated parameter knot. Reuse all original constraints, map and pixels. To remove an interior anchor, fit the two free control points of one cubic by least squares at 63 interior parameters spanning the joined intervals. Keep both outer endpoints fixed. Subsequent solves evaluate the target at each frozen sample parameter. Validate full cubics on the common partition of original and edited knots. A removed target join can therefore remain a source join.

Reset requests the original source position at every sample. For captures on a deformed preview, bound the accepted displacement along the inverse trace using the bind map's inverse stretch bound. For display and subsequent handle editing only, fit inverse positions at thirds of each interval. Bisect while any of 15 interior probes differs by more than 0.01 original px, to depth 12. This display approximation has no continuous error guarantee. The solver uses exact captured correspondence. The editable reset trace can have additional handles.

Deleting an early guard keeps the original triangulation and rebuilds the fixed vertex set from the perimeter and surviving guard chains, including shared vertices. Drop the removed guard's error allowance. Deleting a moving or later protected curve drops its equations. Solve the remaining absolute configuration before publishing it. Converting a target to protection captures the currently visible line through the accepted inverse and retains the current map at conversion.

Unlocking keeps the accepted map without solving. Restore the previous moving binding, including inserted anchors, when the conversion frame is still current. Otherwise bind the visible trace through the current inverse and carry over any previous influence radius. For an initial protection curve, release its fixed vertices while retaining the perimeter and all pins shared with surviving guards. Subsequent edits use the resulting moving constraints (FR-PROT-002).

## 3. Mesh and constraints

Start with a regular grid and consistent diagonal convention. Include the true final row and column. Store vertex coordinates in full-resolution pixels at every preview level. Use local refinement near strong curvature, mask boundaries and unresolved constraint residuals.

The [PoC B refinement experiment](shape-preservation.md) supports one level of local subdivision around immutable original-coordinate guides. Choose the guides before binding. Subsequent edits leave topology and sampling fixed. For multi-segment traces omit grid crossings within 0.45 local pitches of an interior join and retain the join itself. Check continuous error even where samples were omitted.

For a sample p inside source triangle (a,b,c), compute barycentric weights λ summing to one. Insert a row in C with up to three nonzeros. The constraint is λ₁Dₐ + λ₂Dᵦ + λ₃D𝚌 = T(p)−p. A protected position has right-hand side zero. Split or refine at critical intersections. A linked intersection must use one consistent destination.

### Constraint analyzer

- Keep provenance from each equation to curve, section and user action. Consolidate coincident equal requests. Report inconsistent coincident destinations before factorization.
- After eliminating fixed values, test rows with zero free coefficients. Drop satisfied rows and report nonzero residuals.
- Multiple samples within one triangle describe an affine map with only three local degrees of freedom per component. Avoid oversampling as independent hard equations. Test independent rows, check omitted samples, refine where the piecewise affine space is inadequate.
- Distinguish insufficient mesh resolution, dependent equations, unanchored null modes, contradictory targets and numerical failure. A singular factorization alone cannot identify the cause.
- Keep the last valid solution. Never silently turn hard constraints into penalties.

### Influence and protection

The [continuous constraint trial](continuous-constraints.md) embeds protection and correction polylines as mesh edges. Prescribe the linearly interpolated displacement at every edge endpoint. The difference between the required and computed displacements is affine on each edge, so its maximum norm is bounded by the endpoint errors. This argument depends on checking the entire edge chain and on linear correspondence.

For local correction, build the union of active support regions. Pin the exterior. Preserve exact original pixels outside that union. Global mode removes the radius cutoff. Apply fixed image boundaries separately. Determine Side A/B from oriented tangents, keep side assignment stable through editing and handle endpoint caps explicitly.

For normalized distance t clamped to [0,1], use smooth weight 1−3t²+2t³ or linear 1−t. For Gaussian use a normalized truncated profile with zero at the cutoff. Interpolate the radii along arc length. Treat falloff as a preference in overlaps. A union of domains alone cannot enforce each curve's independent influence. Test a weighted displacement prior and verify distant constraints remain unchanged. Validate each profile on an isolated straight translation before accepting it.

Pin all geometry needed to keep Fixed regions unchanged. Copy protected pixels exactly and verify continuity at mask edges. Feather outside the protected core. Warn if a movable hard constraint conflicts with protection.

### Fixed influence in the editor

[InfluencePlan](../managed/Engine/InfluencePlan.cs) uses frozen original sample positions in pixels. For each mesh vertex, project onto the nearest segment of each finite curve's sampled polyline with the segment parameter clamped to [0,1]. This gives circular endpoint caps. Use the cubic smooth weight above at distance divided by radius. Interpolate the two corresponding hard-sample displacement vectors with the same segment parameter.

Let wᵢ be the weights, dᵢ the interpolated displacements and g = Σ wᵢ dᵢ / max(1, Σ wᵢ). Add λ‖D−g‖²/2 to the original bending objective at each free vertex. Add λ to the diagonal and λg to the load before constraint elimination. The initial trial uses λ = 0.1 for exclusively finite curves and 0.1 max(wᵢ) when Full curves are present. All-Full sessions use the unchanged bending system. This preference guides the common solve. Hard samples, continuous residual checks, protection, boundaries and foldover tests remain mandatory. The reference profile is a preference and actual motion can differ under other constraints.

When every moving curve has finite support, a free vertex must fit inside at least one source sample's radius with clearance for its longest incident edge. Each triangle incident to that vertex lies inside the same convex disc. All other vertices are pinned. Consequently no moving triangle reaches beyond the union of the requested supports and unchanged faces copy original pixels directly. The test is conservative near the edge and for narrow bands. Smooth weights use sampled chords, so a tightly curved trace can differ from the sampled profile. A Full curve makes the global domain available, including outside finite curves' bands.

Radius changes invalidate the constrained factor. New targets reuse the prepared nearest-segment weights and factor. The method currently scans source segments during preparation and stores nonzero vertex contributions. The preference constant and memory cost on dense sessions remain experimental. The experimental corrected metric and alternative priors are excluded from this trial.

## 4. Initial numerical formulation

Let D contain X and Y displacement columns. L is a discrete Laplace operator. For an irregular mesh use stiffness K and positive lumped mass M with Q = KᵀM⁻¹K. The uniform reference harness uses Q = LᵀL on the free grid. Document boundary treatment because it changes the solution.

Minimize ½ tr(DᵀQD) subject to CD = B. Optional weighted soft rows R with desired displacements U add RᵀWR to Q and RᵀWU to the right-hand side G. Eliminate fixed values consistently before solving.

$$
\begin{bmatrix}Q&C^T\\ C&0\end{bmatrix}
\begin{bmatrix}D\\\Lambda\end{bmatrix}
=
\begin{bmatrix}G\\B\end{bmatrix}
$$

The matrix is symmetric indefinite. Use sparse LU first, or an indefinite solver with appropriate pivoting. Positive-definite Cholesky requires a verified reduced formulation. Check finite results, scaled numerical residuals and full-resolution geometric errors independently.

For a conforming mesh with fixed perimeter, the [reduced bending system](../managed/Engine/BendingSystem.cs) uses Cholesky after eliminating prescribed displacements. Keep the full interior energy when computing the free matrix and right-hand sides. The original point-sample KKT trial retains LU.

The optional [corrected metric](../managed/Engine/MetricBending.cs) applies stiffness and mass evaluated on deformed triangles. Iterate projected corrections from the original-coordinate solution with the cached factor. This tests a fixed point of successive quadratic problems. Convergence and uniqueness on arbitrary inputs remain open. Keep the source metric as the baseline.

The [shape prior trial](photographic-cues.md) adds one fixed quadratic term to the source bending system before eliminating hard constraints. Membrane tension, displacement screening, contrast weighting and shared straightening of detected tracks are alternatives. Compute cues once from original distorted samples. A learned amplitude for each displacement component keeps the objective homogeneous and identity stationary at rest. Apply the same continuous protection, correspondence and foldover checks. Strong edges alone cannot establish intended straightness.

| Change | Minimum work if preconditions hold |
|---|---|
| Target positions only | Reuse factors and solve two right-hand sides |
| Same nonzero pattern, new coefficients | Repeat numerical factorization, reuse supported symbolic analysis |
| Topology, constraint support or active-domain change | Rebuild and analyze |
| Pan, zoom or overlay change | Redraw only unless preview resolution changes |

Automatic radius, correspondence or active validity constraints may change the matrix even during dragging. Cache by actual matrix inputs. Cancel stale jobs and discard results from old generations.

## 5. Geometry validity and rendering

### Strip rendering · M5d

Full export calls RenderRegion for successive half-open rectangles [0,w) × [top,top+rows). A strip normally contains at most 256 rows or 16 MiB of packed samples, whichever is smaller. A single exceptionally wide row sets the minimum. The caller supplies a reusable buffer disjoint from the source. Only the prefix corresponding to the requested rectangle is valid. On identity this variant copies the requested rows so that subsequent byte-order changes cannot alter the source.

The existing 128 × 128 tile traversal, global pixel centers and mesh order still decide coverage. Bins are local to each call. Filters can read across all strip boundaries. Clipping, alpha weighting, adaptive filtering and stationary pixels follow the full-frame rules. Each output pixel is rendered once. Packing for PNG, TIFF or JPEG happens afterwards. The final strip can be shorter and need not align with tile boundaries. See the [memory and publication protocol](architecture.md#large-image-export-m5d).

### ICC display conversion · M5c.3

The desktop path supports v2 and v4 RGB matrix profiles with D50 XYZ colorants and monotone sampled, gamma or parametric tone curves (functions 0–4 in the [ICC specification](https://www.color.org/specification/ICC.1-2022-05.pdf)). Decode each straight source channel with its own curve. For row vectors multiply by the source colorant matrix and inverse destination matrix. The colorants already refer to the profile connection space. Use relative colorimetric intent without black point compensation. Clip linear destination components to [0,1] and index a 65,536-entry inverse table per channel built from half-code boundaries. Alpha bypasses the matrix and maps independently to display precision. Composite on the checkerboard only after conversion.

An exploratory Windows TranslateBitmapBits trial on random Adobe RGB to sRGB codes differed by up to 26 RGB8 levels from LittleCMS near gamut limits. A direct matrix implementation avoids that approximation and adds no deployed library. Profiles requiring multidimensional lookup tables remain unsupported. The display path does not implement proofing, perceptual gamut mapping or calibration loading.

Keep the existing encoded interpolation for preview, inspection and export (NFR-QUAL-009, 020). A half-pixel black/white sRGB blend rounds to 128 in encoded space and 188 in linear light. On the astronaut photograph, horizontal half-pixel linear interpolation raised channel codes by 0.378 on average, 8.08 at the 99th percentile and 47.71 at maximum. This isolates a sampling decision from display accuracy. An optional linear-light renderer would need consistent filtering, alpha weighting and session settings.

### Interpolation comparison · M5b.2

Each method evaluates the same inverse location in encoded RGB. Before clamping to the source sample range, copy stationary faces and centers with less than 1e-9 px displacement on both axes. This matters for Mitchell, which can smooth even at integer positions. Keep the full-image boundary rule when inspecting a crop. Round and clip once.

| Choice | Separable sampling per axis |
|---|---|
| Bicubic (Catmull–Rom) | Four samples with the existing cubic below. Default. |
| Bilinear | Two samples with the interactive linear weights applied to original pixels. |
| Mitchell–Netravali | Four samples, B = C = 1/3. For absolute distance d below 1 use (16 − 36d² + 21d³)/18. From 1 to 2 use (32 − 60d + 36d² − 7d³)/18. |
| Lanczos 3 | Six samples, sinc(d) sinc(d/3) for d below 3, with sinc(d) = sin(πd)/(πd) and sinc(0) = 1. |

Normalize Mitchell and Lanczos weights per axis to preserve constants in the fixed-footprint sampler.

### Adaptive anti-aliasing · M5b.3

For each triangle compute the derivative J of the inverse affine map in source pixels per output pixel. The eigenvectors of J Jᵀ give the source directions and the square roots of its eigenvalues give their scales s. This detects squeezing even if stretching in another direction preserves area.

Use unit filter width through s = 1.25. For each direction set t = clamp(4(s − 1.25), 0, 1) and multiply the kernel width by 1 + (min(s, 8) − 1)t²(3 − 2t). The transition reaches full width at 1.5. If both widths are one, use the existing sampler. Otherwise transform each source offset by the inverse of this symmetric stretch and multiply the two selected kernel weights. Replicate edge samples, normalize by the sum of all weights and round and clip once. Preserve the stationary face and unchanged center rules.

The 8× cap bounds sampling work. Residual aliasing can remain beyond the cap or at preserved centers. Filter widths can vary across triangle edges. See `benchmarks/anti_alias.py` for synthetic and photographic comparisons.

### Transparent sampling (M5c.2)

[AlphaSum](../managed/Engine/AlphaSum.cs) applies to straight color with a fourth unsigned opacity channel. For weights w, native alpha a and one encoded color channel c, accumulate W = sum(w), A = sum(w a), C = sum(w a c) in double precision. W is one for normalized kernels and the actual tap sum for the adaptive footprint. Round A/W to nearest even and saturate to the channel range. If the result is zero, write transparent black. Otherwise round and saturate C/A for each color. Using A before clipping preserves constant foreground color even when a signed kernel overshoots. A zero-alpha tap contributes no color. Signed kernels can still ring around actual changes in opacity or visible color.

The original copy path takes precedence, preserving all four samples including hidden color for identity, stationary faces and unchanged centers. Preview bilinear, final bilinear, Catmull–Rom, Mitchell, Lanczos 3 and directional filtering use common inverse coordinates for opacity and color. No linear-light conversion is applied.

[AlphaPreview](../managed/Desktop/AlphaPreview.cs) integrates each source pixel over its overlap with reduced preview bins. For a w by h source and W by H preview, measure horizontal coordinates in units of 1/W source pixel and vertical in 1/H. Each source pixel spans W by H units and each output bin covers w by h units. Accumulate alpha and color times alpha across this area before reducing to eight bits. The checkerboard is drawn separately.

### Standalone RGB16 sampling (M5c.1)

The same tile traversal, face ownership, inverse coordinates, kernel weights, adaptive footprint and unchanged-center bypass apply to RGB8 and RGB16 PNG. Read packed unsigned 16-bit samples in encoded RGB, accumulate in double precision, round ties to even and saturate to [0,65535] once. No color transform or 8-bit raster enters this calculation. After native rendering, the desktop adapter uses integer division `(value + 128) / 257` for inspection display and JPEG. The reduced interactive raster remains independent. Photoshop's provisional [0,32768] convention is outside this file renderer.

### Standalone final RGB8 sampling · M5a

[FinalRenderer](../managed/Engine/FinalRenderer.cs) partitions the original output into 128 × 128 pixel tiles and bins destination triangles in mesh order. Inside each tile the first face containing a center owns it, with the preview's 1e-10 barycentric allowance. Reject incomplete coverage and nonfinite or collapsed area ratios (≤ 1e-6). Skip sampling for identity and copy stationary faces exactly. Workers own disjoint output pixels and read across tile boundaries from one original buffer.

For the inverse point (X,Y), subtract 0.5 from each coordinate and clamp to the input sample range. For fractional part t and consecutive samples a,b,c,d starting one before the floor, evaluate Catmull–Rom as `b + t/2 ((c-a) + t ((2a-5b+4c-d) + t (3(b-c)+d-a)))`. Repeat edge indices. Evaluate four rows then one column in double precision per encoded RGB channel. Round ties to even and saturate to [0,255] only after both axes. The two axes evaluate a single 4 × 4 sample footprint. Ringing and compression aliasing remain possible.

Before decoding, recheck the accepted hard samples and complete moving and protected curve bounds using the same frozen correspondences as editing. Try 0.05 px first. For an accepted Approximate correction, allow moving curves up to the recorded error bound between samples. Hard samples and protection retain their strict budgets. Do not solve again, relax tolerances or change the mesh. Geometry agrees with the preview in original coordinates. The lower-resolution bilinear preview and bicubic output have different sample footprints.

For source and destination triangle edge matrices P and Qₜ, compute J = QₜP⁻¹. Reject singular source elements, nonfinite values, inverted or nearly collapsed destination elements. Use det(J) for signed area ratio and singular values for local stretching and anisotropy. Test boundary self-intersections and nonadjacent overlap where global injectivity is unproven. Positive area alone is insufficient for arbitrary boundaries.

If a valid solution cannot be found, keep the last valid preview. Offer explicit influence adjustment. An invertibility-aware method may rescue valid targets that a bending-only solver overshoots. Never silently shorten the requested motion.

Rasterize destination triangles into output tiles with a consistent edge ownership rule. Map destination barycentric coordinates to original vertices, then sample the immutable original exactly once. Use inverse footprint filtering for compression. Define alpha handling, clipping and rounding explicitly. Bypass interpolation for identity and unchanged regions. Never bake overlays into pixels.

## 6. Evidence and limitations

The [PoC B experiments](poc-b.md) compare the managed port with SuperLU and measure off-curve errors separately from constraint accuracy. On one known distortion, adding feature information improved reconstruction substantially more than halving mesh spacing.

Earlier synthetic checks in the design discussion gave 7.78 px movement at a protected point under additive falloff and zero under a joint one-dimensional solve. Stronger displacement produced nine inverted intervals despite exact constraint positions. A separate 2D test used only vertical displacement and curve-aligned rows. At 64 px spacing its intermediate maximum error was 0.051 px. These historical observations are illustrative. The included benchmark below tests a different system.

### Local reference run · 13 December 2026

Run `python benchmarks/reference_solver.py` from the project root. Python 3.11, NumPy 1.23.5, SciPy 1.13.0, SuperLU, one OpenBLAS thread requested. Grid spacing approximates 128, 64 and 32 px on the R5 photograph. Outer vertices are fixed. Each sampled triangle uses weights 0.5, 0.3, 0.2. Timings exclude rendering, geometry validation and image transfer. One factorization per configuration, one warm-up then 30 two-column solves. Times in milliseconds.

| Grid | Free vertices | Rows in C | Ordering | Factor | Solve median | Solve p95 |
|---|---:|---:|---|---:|---:|---:|
| 65 × 44 | 2,646 | 20 | MMD_AT_PLUS_A | 13.13 | 0.81 | 1.01 |
| 65 × 44 | 2,646 | 20 | COLAMD | 14.95 | 0.44 | 0.51 |
| 129 × 87 | 10,795 | 100 | MMD_AT_PLUS_A | 258.40 | 5.65 | 6.02 |
| 129 × 87 | 10,795 | 100 | COLAMD | 87.62 | 3.53 | 3.84 |
| 257 × 172 | 43,350 | 250 | MMD_AT_PLUS_A | 5,995.43 | 47.70 | 48.80 |
| 257 × 172 | 43,350 | 250 | COLAMD | 673.61 | 20.22 | 20.52 |

Maximum absolute component residual at constrained samples was below 2 × 10⁻¹³ px. This measures algebraic agreement only. The fixture does not test curve accuracy between samples, image quality, CSparse.NET speed or peak memory. The variable constraint count confounds comparisons across sizes. Compare orderings within a row size.

Begin the interactive trial at 64 px, refine after release and validate on the final mesh. The 32 px reference exceeded the provisional 10 ms solve allocation even with COLAMD. Benchmark representative intersecting and clustered curves, including fixed constraint counts, then gate larger 176k and 700k stress cases on memory estimates.

## 7. Alternatives and evidence

The [rigid MLS comparison](rigid-mls.md) tests point correspondences with inverse-square and inverse-fourth distance weighting. The continuous fit interpolates its pins. Sampling that fit on the common triangular grid can move off-grid pins. Both candidates need separate protection checks at every crossed triangle edge even when the submitted samples pass.

- [Schaefer, McPhail and Warren, MLS](https://people.engr.tamu.edu/schaefer/research/mls.pdf) and [Kanamori et al., wide-angle correction](https://kanamori.cs.tsukuba.ac.jp/publications/sccg2011/sccg2011_kanamori.pdf) motivate a rigid MLS comparison. Check line residuals and folds explicitly.
- [Mixed finite elements](https://igl.ethz.ch/projects/mixed-fem/mixed-finite-elements-sgp-2010-jacobson-et-al.pdf) informs energy discretization. Compare ARAP on architecture if windows shear excessively.
- [Locally injective mappings](https://doi.org/10.1111/cgf.12179) and [bounded distortion](https://www.cs.jhu.edu/~misha/ReadingSeminar/Papers/Lipman12.pdf) inform validity-preserving alternatives.
- Keep additive falloff as a negative control and global thin plate splines as a smoothness reference. Compare the same traces, masks and sampling kernels across candidates.
