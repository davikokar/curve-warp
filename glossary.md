# Curve Warp | Domain glossary

Use these terms in the [PRD](docs/prd.md), user interface, code and tests. A candidate technique does not imply a production decision.

## Photographic correction

| Term | Meaning |
|---|---|
| Curve Warp | Product family for interactive photographic correction, comprising Curve Warp Desktop and Curve Warp for Photoshop. |
| Curve Warp Desktop | Independent Windows application for opening photographs, editing corrections, saving sessions and exporting files without Photoshop. |
| Curve Warp for Photoshop | Photoshop CS6 x64 add-in that opens the shared editor on a host capture and returns the result through the native filter. |
| Curve Warp Engine | Internal component shared by both products for geometry, deformation, validation and image sampling. It runs independently of the interface and host. |
| Shared Editor | The interface and editing behavior common to both products. Available file and host commands depend on how the editor was launched. |
| Photographic Correction | Adjust unwanted geometry while preserving the natural appearance of the photograph. |
| Image Feature | Recognizable edge or contour, such as a horizon, roofline, arch or window frame. |
| Geometric Distortion | Unwanted deviation from the intended geometry of a feature. |
| Image Warping | Spatial transformation of photographic content. |
| Output Strip | A full-width group of destination rows rendered together from the immutable source. The same storage can be reused for the next rows. |
| Source Profile | Embedded ICC description of the photograph’s encoded colors. For untagged input the editor assumes sRGB for display. This assumption does not embed a profile. |
| Monitor Profile | ICC description assigned to the Windows display containing most of the editor. |
| Display Transform | Mapping of source RGB values to the monitor’s RGB values for viewing. Alpha and saved samples stay independent of this mapping. |
| Feature-Based Warping | Deformation driven by recognizable image features. |
| Curve-Based Image Warping | Feature-based warping driven by changes to Control Curves. |
| Original Image | Immutable source pixels captured at session start. |
| Deformed Image | Result of applying the current mapping to the original. |
| Current Preview | Display of the latest accepted deformation at the current preview quality. |

## Geometry and tracing

| Term | Meaning |
|---|---|
| Control Curve | User-defined geometry associated with a photographic feature. |
| Control Point | Any point defining or influencing curve geometry. |
| Anchor Point | Editable position on the curve. |
| Endpoint | First or last anchor of an open curve. |
| Intermediate Point | Anchor between the endpoints. |
| Curve Segment | Portion between consecutive anchors. |
| Line Segment | Straight connection between two points. |
| Polyline | Sequence of connected straight segments. |
| Freehand | Continuous pointer trace fitted to editable geometry. |
| Magnetic | Drawing mode that follows nearby photographic edges. |
| Search Radius | Maximum cursor distance for candidate edges. |
| Edge Sensitivity | Control over acceptance of weaker edges. |
| Edge Confidence | Indication of reliability along a detected trace. |
| Fit to Edge | Refine an existing unbound curve or selected section against image edges. |
| Simplification Tolerance | Allowed geometric deviation while reducing editable points. |
| Bézier Curve | Parametric segment determined by control points. |
| Bézier Handle | Off-curve control affecting tangent direction and segment shape. |
| Corner | Independent handle lengths and directions. |
| Smooth anchor | Oppositely aligned handles with independent lengths. |
| Symmetric anchor | Oppositely aligned handles with equal lengths. |
| Tangent | Local direction of a curve. |
| Curvature | Rate of change of direction with arc length. |
| Spline | Joined polynomial segments with chosen continuity conditions. |
| Arc Length | Distance measured along a curve. |
| Curve Parameterization | Mapping from a parameter to positions on a curve. Equal parameter steps may have different lengths. |

## Binding and edits

| Term | Meaning |
|---|---|
| Unbound Curve | Editable trace with no deformation contribution. |
| Session File | A versioned `.curvewarp` archive of editable correction geometry and editor settings for one original photograph. |
| Photo Fingerprint | SHA-256 of the original file bytes used to match a session to its photograph even after a move or rename. |
| Bind Curve | Capture the source correspondence and establish an editable target without a visible jump. |
| Bound Curve | Curve associated with the image through binding. |
| Binding State | Whether the source and target relationship exists. |
| Binding History Independence | Equivalent original source correspondences, absolute targets, protection and solver settings produce the same field regardless of when the moving curves were bound or edited. |
| Source Curve | Original feature geometry in original image coordinates, fixed except during Edit Source. |
| Target Curve | Desired editable feature geometry. |
| Curve Correspondence | Association between specific source and target positions. |
| Parameter Knot | Position of an editable anchor in the original binding's parameterization. Each original segment spans one unit. |
| Editing Lock | Prevents accidental geometry edits independently of binding. |
| Draw Curve | Trace a photographic feature. |
| Add / Move / Remove Anchor Point | Insert, reposition or delete an on-curve control. |
| Reshape Curve | Edit anchors, handles or segments manually. |
| Straighten Curve | Transform a whole curve or section into straight geometry. |
| Best Fit | Orientation and position minimizing squared perpendicular distance with arc-length weighting. |
| Rotation Center | Pivot around which a rotation is performed. |
| Maintain Straightness | Persistent editing constraint keeping a straightened segment straight. |
| Strength | Multiplier on the requested source-to-target displacement. |
| Reset Curve | Set target equal to source while remaining bound. |
| Disable | Suspend a contribution without losing configuration. |
| Unbind | Remove the binding and return to tracing. |
| Protection Curve | Hard constraint requiring zero further displacement along a curve from the moment it is protected. A trace on a corrected preview retains its current position. |
| Protection Mask | Region with fixed or otherwise constrained motion. |
| Linked Intersection | Explicit shared point that edits connected curves together. |
| Hard / Soft Constraint | Required geometry within tolerance / weighted preference with reported residual. |

## Deformation and validity

| Term | Meaning |
|---|---|
| Deformation | Geometric modification of image content. |
| Deformation Constraint | Condition on the mapping of original positions. |
| Displacement Vector | Change in position, target minus source. |
| Displacement Field | Function assigning displacement vectors to source positions. |
| Deformation Field | Mapping assigning destination positions to source positions. |
| Influence Region | Spatial extent where a correction may affect pixels. |
| Influence Radius | Distance controlling the extent of a correction. |
| Full | Editor setting that allows influence across the photograph while keeping image edges fixed. |
| Deformation Grid | Display overlay showing where regularly spaced original image lines move under the accepted correction. |
| Reference Positions | Two distinct points chosen on a target curve to define a straightening line. |
| Influence Control Point | Position specifying local radius on one or both sides. |
| Falloff Function | Profile describing declining influence with distance. |
| Fixed Point / Region | Position or area constrained to remain unchanged. |
| Identity Transformation | Mapping that leaves every position unchanged. |
| Continuity | Absence of spatial jumps. |
| Smoothness | Gradual variation of deformation direction and magnitude. |
| Foldover | Local inversion of image geometry. |
| Stretching / Compression | Increase / decrease in distance between nearby positions. |
| Deformation Artifact | Unwanted effect such as blurring, discontinuity, overlap or unnatural curvature. |
| Constraint Residual | Difference between achieved and requested positions. |
| Field Error | Distance between the computed mapping and a known reference mapping at a test position, including positions away from control curves. |
| Signed Area Ratio | Oriented destination triangle area divided by oriented source area. Zero indicates collapse and a negative value indicates inversion. |
| Mesh | Vertices, edges and faces representing the deformation domain. |
| Refinement Guide | Original-coordinate geometry supplied at session creation to select denser mesh cells. It imposes no displacement or protection. |
| Shape Prior | A fixed preference among fields satisfying the same hard constraints, such as limiting displacement or preserving a pattern inferred from the original image. |
| Conforming Mesh | A mesh in which each constrained source segment follows a connected chain of triangle edges. |
| Continuous Polyline Constraint | A prescribed mapping along every point of a source polyline with linear correspondence between consecutive knots. |
| Chord Error | Difference between a curve position and the position at the same parameter on the straight segment connecting its endpoints. |
| Barycentric Coordinates | Weights expressing a position relative to triangle vertices. |

## Image processing and host

| Term | Meaning |
|---|---|
| Pixel | Addressable image sample. |
| RGB16 | Three unsigned 16-bit channels per pixel. Standalone RGB16 PNG and TIFF use 0 to 65535 per channel. WPF calls the packed format Rgb48. The CS6 filter uses 0 to 32768 in 16-bit words. See [CS6 sample conversion](docs/m6d4.md). |
| Straight Alpha | Color is stored independently of opacity. A fully transparent pixel can retain hidden color. Also called unassociated alpha. |
| Premultiplied Alpha | Color is multiplied by opacity. Filtering this associated color with the same weights as opacity prevents hidden colors from bleeding into visible edges. |
| Native Depth | The original channel precision used for final sampling before conversion for display or JPEG. |
| Image Coordinates | Positions independent of zoom and pan. |
| Screen Coordinates | Positions in the displayed viewport. |
| Coordinate Transformation | Conversion between coordinate systems. |
| Forward Mapping | Original position to destination position. |
| Inverse Mapping | Destination position to original sampling position. |
| Resampling | Construction of output pixels from original samples. |
| Interpolation | Estimation at noninteger sample positions. |
| Cumulative Resampling | Repeated sampling of previous outputs with potential quality loss. |
| Boundary Handling | Treatment of borders and missing source samples. |
| Bit Depth | Bits representing a channel sample. |
| Preview / Full Resolution | Interactive display dimensions / original image dimensions. |
| Host Application | Adobe Photoshop CS6. |
| Host Session | One invocation of the native Photoshop filter and its dedicated editor process. |
| RGB8 Capture | A full-resolution, top-down snapshot of Photoshop RGB8 input and its available document profile. The editor uses the same source for preview reduction and inspection. |
| Add-in | Overall integration product. The filter is one component. |
| PiPL | Plug-in Property List, the resource describing a filter and its entry point to Photoshop. |
| Active Channels | Planes exposed to a filter for the current operation. The count can differ from the document's full channel inventory. |
| Photoshop Document | Image document open in the host. |
| Active Layer | Currently selected layer targeted for processing. |
| Editable Transparency | Photoshop supplies the active raster layer’s opacity as a writable plane after its color planes. A layer mask is a separate channel. |
| Viewport | Visible part of the canvas. |
| Overlay | Display-only graphics excluded from output. |
| Editing Session | Working state of one photograph. Desktop can save it for resumption and export multiple results from it. A host session ends on Apply or Cancel. |
| Editing History | Reversible sequence of completed editing operations within one session. A completed drag contributes at most one operation. |
| Session Checkpoint | In-memory snapshot of accepted geometry, correspondence and mapping used to restore an editing state. |
| Correction Preset | Reusable correction configuration for another image. |
| Full-resolution Export | Desktop writes a validated correction at original dimensions to a new image file. Saving a session preserves editable work separately. |
| Apply | Return the validated correction to Photoshop as one undoable operation. The older Desktop command Apply preview saves only a preview. |
| Cancel | Stop the active operation without publishing partial output. Cancelling Desktop export retains the session. Cancelling a host session leaves the Photoshop document unchanged. |

## Candidate techniques

- **Moving Least Squares (MLS)** fits local transformations to weighted geometry.
- **Rigid MLS** fits a translation and rotation at each query position. Neighboring fits may differ, so the resulting field can still stretch or bend an object.
- **Line segment deformation** uses corresponding segments to drive the mapping.
- **Thin Plate Spline (TPS)** interpolates positions using a bending-energy model.
- **Radial Basis Function (RBF)** depends on distance from a center.
- **Mesh-Based Warping** transfers image content through a deformed mesh.
- **Biharmonic deformation** favors smooth displacements by penalizing a squared Laplacian.
- **As-Rigid-As-Possible (ARAP)** favors local shape preservation.

Prefer Bind Curve over Lock Line, Source and Target over Old and New, Straighten over Flatten, and Influence Radius and Falloff over informal synonyms.
