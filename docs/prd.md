# Curve Warp | Product requirements document

## 1. Document control

Version 1.2 · 30 December 2026 · Davide Seddio · Curve Warp · English

Consolidated baseline from six rounds. IDs are permanent. Never reuse a retired ID. Priorities apply at the listed milestone. Must blocks release, Should requires justification for deferral, Could is optional and Won’t excludes scope. Later releases inherit earlier requirements. Targets marked provisional need evidence before becoming release gates.

## 2. Overview

Curve Warp is an interactive image deformation tool that allows users to define and bind control curves to image features, then reshape or straighten those curves while automatically deforming the underlying image in a smooth and continuous manner.

### Supported products

| Product | Input and output | Required environment |
|---|---|---|
| Curve Warp Desktop | Open a local photograph, save and reopen editable sessions, export a corrected file | Windows x64, with or without Photoshop |
| Curve Warp for Photoshop | Capture the active photograph, edit it and return the validated result through the filter | Windows x64 with Adobe Photoshop CS6 x64 |

Both products share Curve Warp Engine, the editing model and the editor interface. The engine is an internal component. Shared correction, quality, privacy and reliability requirements apply to both products. File and host requirements apply to their respective workflows. Each product needs its own release evidence. See the [development roadmap](roadmap.md) for implemented capabilities and remaining work.

Revision 1.1 promotes FR-AUTO-008 from optional future work to a required v0.5 Desktop deliverable. FR-HOST-014 retains its original independence requirement. Neither change implies a production release.

## 3. Objectives

Preserve detail, color and natural proportions. Let users correct geometry directly, see the result immediately and reproduce it later. Keep compatible geometric corrections simultaneous, preserve original data and reject invalid output.

## 4. Users

Landscape, travel, architectural and panoramic photographers, retouchers and HDR workflow developers. Assume basic image navigation skills. Only add-in users need Photoshop experience. Require no mathematical expertise.

## 5. Use cases

| ID | Description |
|---|---|
| UC-001 | Straighten a sea horizon horizontally |
| UC-002 | Correct a leaning church tower vertically |
| UC-003 | Straighten a distorted roofline with minimal surrounding displacement |
| UC-004 | Correct several building edges together |
| UC-005 | Protect a nearby building |
| UC-006 | Manually reshape a landscape feature |
| UC-007 | Trace a high-contrast edge |
| UC-008 | Straighten a selected section |
| UC-009 | Resume a saved session |
| UC-010 | Reuse corrections on aligned exposures |
| UC-011 | Inspect stretching and compression |
| UC-012 | Process a large panorama |
| UC-013 | Automate processing from a saved correction |
| UC-014 | Correct a local photograph and export a new file on a PC without Photoshop |
| UC-015 | Correct a Photoshop document and reverse the result with one Photoshop Undo |

## 6. Scope

Initial scope covers photographic geometry, editing, visualization, persistence and local rendering. Exclude general raster editing, RAW development, HDR merging, panorama stitching, lens calibration, generated fill, semantic recognition, video, cloud processing and mobile apps.

## 7. Domain

Use the [glossary](../glossary.md). An immutable Original Image, Source Curve and editable Target Curve define a correction. Visibility, locking, activation and binding are independent.

## 8. Workflow

In either product, trace and refine a feature, bind it, edit its target, adjust influence, add constraints and inspect. Unbound edits leave existing deformation unchanged. Bound edits update the common preview. Only explicit Edit Source may change bound source geometry. Conflicts and foldovers block final output in both products.

- **Desktop** opens a local photograph. Save or reopen a `.curvewarp` session independently of exporting a corrected image. Cancelling export keeps the session available and leaves the original and existing files intact.
- **Photoshop** starts from the Filter menu. Apply returns the accepted correction as one undoable host operation. Cancel exits without changing the document. The v0.5 session file workflow belongs to Desktop. Saving sessions from the add-in remains a separate decision.

## 9. Functional requirements

### 9.1 Creation

| ID | Release · priority | Requirement |
|---|---|---|
| FR-CURVE-001 | 0.5 · Must | Create open polylines through successive anchors |
| FR-CURVE-002 | 0.5 · Must | Connect consecutive points with straight segments |
| FR-CURVE-003 | 0.5 · Must | Create cubic Béziers interactively |
| FR-CURVE-004 | 1.0 · Must | Draw continuously in Freehand mode |
| FR-CURVE-005 | 1.0 · Must | Follow nearby edges in Magnetic mode |
| FR-CURVE-006 | 1.0 · Must | Switch modes within one curve |
| FR-CURVE-007 | 1.0 · Must | Automatically simplify freehand and magnetic traces |
| FR-CURVE-008 | 1.0 · Must | Adjust Simplification Tolerance |
| FR-CURVE-009 | 1.0 · Should | Preview simplification immediately |
| FR-CURVE-010 | 2.0+ · Should | Support closed curves |

Accept two distinct positions as a minimum. Switching modes keeps prior segments. Simplification respects tolerance. Completing does not bind. Cancel removes unfinished geometry.

### 9.2 Editing

Requires FR-CURVE-001 and FR-CURVE-003. Support editing before and after binding.

| ID | Release · priority | Requirement |
|---|---|---|
| FR-CURVE-011 | 0.5 · Must | Insert anchors without changing shape or correspondence |
| FR-CURVE-012 | 0.5 · Must | Remove anchors while minimizing shape change |
| FR-CURVE-013 | 0.5 · Must | Move individual anchors |
| FR-CURVE-014 | 0.5 · Must | Edit Bézier handles |
| FR-CURVE-015 | 0.5 · Must | Support Corner, Smooth and Symmetric anchors |
| FR-CURVE-016 | 0.5 · Must | Convert anchor types |
| FR-CURVE-017 | 1.0 · Must | Select and move multiple anchors |
| FR-CURVE-018 | 1.0 · Must | Reshape by dragging a segment |
| FR-CURVE-019 | 0.5 · Must | Move entire curve |
| FR-CURVE-020 | 1.0 · Must | Constrain horizontal, vertical and 45° increments |
| FR-CURVE-021 | 0.5 · Must | Position with subpixel precision independent of zoom |
| FR-CURVE-022 | 1.0 · Must | Nudge via keyboard |
| FR-CURVE-023 | 1.0 · Must | Use Shift for larger increments |
| FR-CURVE-024 | 1.0 · Should | Enter X and Y numerically |

### 9.3 Edge detection

Requires FR-CURVE-005 and FR-CURVE-007.

| ID | Release · priority | Requirement |
|---|---|---|
| FR-EDGE-001 | 1.0 · Must | Snap to edges of either contrast direction |
| FR-EDGE-002 | 1.0 · Must | Limit snapping to Search Radius |
| FR-EDGE-003 | 1.0 · Must | Adjust Edge Sensitivity |
| FR-EDGE-004 | 1.0 · Must | Click to pin mandatory anchors |
| FR-EDGE-005 | 1.0 · Must | Temporarily suspend snapping with a modifier |
| FR-EDGE-006 | 1.0 · Must | Undo last detected section |
| FR-EDGE-007 | 1.0 · Must | Fit to Edge on completed unbound curves |
| FR-EDGE-008 | 1.0 · Should | Fit a selected curve section |
| FR-EDGE-009 | 1.0 · Should | Indicate high, medium or low confidence |
| FR-EDGE-010 | 1.0 · Must | Preserve continuity near parallel edges |
| FR-EDGE-011 | 2.0+ · Could | Evaluate local machine learning |

Handle gradual transitions and arbitrary orientations. Seek subpixel precision. Preserve pins and allow manual correction. Exclude a Magnetic Smoothing control. Simplification remains independent.

### 9.4 Binding

| ID | Release · priority | Requirement |
|---|---|---|
| FR-BIND-001 | 0.5 · Must | Bind a completed curve |
| FR-BIND-002 | 0.5 · Must | Maintain independent source and target |
| FR-BIND-003 | 0.5 · Must | Unbind and remove the contribution |
| FR-BIND-004 | 0.5 · Must | Reset target to source while bound |
| FR-BIND-005 | 0.5 · Must | Delete curve and contribution |
| FR-BIND-006 | 1.0 · Must | Disable and re-enable without losing settings |
| FR-BIND-007 | 1.0 · Must | Edit Source on original pixels |
| FR-BIND-008 | 1.0 · Must | Preserve target during source editing |
| FR-BIND-009 | 1.0 · Must | Trace on Original Image |
| FR-BIND-010 | 1.0 · Must | Trace on Current Preview by default |

On original view initialize the target from the current mapped source. On preview view find the original source via the inverse mapping. With no deformation source and target coincide. Binding must leave the preview unchanged. Report ambiguous mapping safely. Reset constrains zero displacement. Disable removes that constraint.

### 9.5 Straightening

Requires FR-BIND-001 and FR-BIND-002.

| ID | Release · priority | Requirement |
|---|---|---|
| FR-STR-001 | 0.5 · Must | Best fit minimizing squared perpendicular distances with uniform arc-length weighting |
| FR-STR-002 | 1.0 · Must | Straighten between stationary endpoints |
| FR-STR-003 | 0.5 · Must | Straighten through two distinct draggable reference positions anywhere on the curve |
| FR-STR-004 | 0.5 · Must | Straighten horizontally to 0° |
| FR-STR-005 | 0.5 · Must | Straighten vertically to 90° |
| FR-STR-006 | 1.0 · Must | Set absolute angle |
| FR-STR-007 | 1.0 · Must | Add relative rotation to best fit |
| FR-STR-008 | 1.0 · Must | Choose rotation center and drag pivot |
| FR-STR-009 | 1.0 · Must | Enter decimal angles |
| FR-STR-010 | 1.0 · Must | Rotate interactively |
| FR-STR-011 | 1.0 · Must | Apply to entire curve or selected section |
| FR-STR-012 | 1.0 · Should | Smooth transitions at section boundaries |
| FR-STR-013 | 1.0 · Must | Optionally Maintain Straightness until released |
| FR-STR-014 | 2.0+ · Could | Minimize absolute perpendicular displacement |

Redundant anchors must not bias best fit. Fixed-angle default minimizes squared displacement. Relative rotation defaults to midpoint. Offer first or last endpoint, point on curve, arbitrary image point and image center too. At 12° best fit an absolute 5° yields 5° and a relative +5° yields 17°. Preserve unselected geometry outside transitions.

### 9.6 Transformations

| ID | Release · priority | Requirement |
|---|---|---|
| FR-TRANS-001 | 0.5 · Must | Translate target |
| FR-TRANS-002 | 1.0 · Must | Rotate |
| FR-TRANS-003 | 1.0 · Must | Scale |
| FR-TRANS-004 | 1.0 · Must | Smooth |
| FR-TRANS-005 | 1.0 · Must | Make Parallel |
| FR-TRANS-006 | 1.0 · Must | Make Perpendicular |
| FR-TRANS-007 | 0.5 · Must | Default to perpendicular projection where valid |
| FR-TRANS-008 | 1.0 · Must | Offer relative arc-length correspondence and fall back when projection reverses order or collapses positions |
| FR-TRANS-009 | 1.5 · Should | Preserve total arc length where compatible |
| FR-TRANS-010 | 1.0 · Must | Set Strength from 0–200%, default 100% |
| FR-TRANS-011 | 2.0+ · Should | Fit circular arc |
| FR-TRANS-012 | 2.0+ · Should | Fit elliptical arc |
| FR-TRANS-013 | 2.0+ · Could | Correct closed circles, ellipses and rectangles |

Scale the source-to-target displacement once. At 50% each correspondence moves halfway. Validate overcorrection. Zero strength retains stationary constraints.

### 9.7 Propagation

| ID | Release · priority | Requirement |
|---|---|---|
| FR-DEF-001 | 0.5 · Must | Fixed Influence Radius |
| FR-DEF-002 | 1.0 · Must | Automatic radius as production default |
| FR-DEF-003 | 1.0 · Must | Global influence |
| FR-DEF-004 | 0.5 · Must | Radius in pixels |
| FR-DEF-005 | 1.0 · Must | Percentage of shorter dimension |
| FR-DEF-006 | 1.0 · Must | Numerical and slider adjustment |
| FR-DEF-007 | 1.5 · Should | Interactive influence boundaries |
| FR-DEF-008 | 0.5 · Must | Smooth Falloff by default |
| FR-DEF-009 | 1.0 · Must | Linear Falloff |
| FR-DEF-010 | 1.0 · Must | Gaussian Falloff |
| FR-DEF-011 | 2.0+ · Could | Custom profile |
| FR-DEF-012 | 1.0 · Must | Set independent radii on oriented sides A and B |
| FR-DEF-013 | 1.0 · Must | Link radii by default and allow unlinking |
| FR-DEF-014 | 1.5 · Should | Add Influence Control Points |
| FR-DEF-015 | 1.5 · Should | Interpolate radii continuously |
| FR-DEF-016 | 0.5 · Must | Rounded endpoint influence by default |
| FR-DEF-017 | 1.0 · Must | Extend endpoint influence by configurable distance |
| FR-DEF-018 | 2.0+ · Could | Taper where endpoint constraints permit |

Use constant width initially. Smooth reference influence at 0, 25, 50, 75 and 100% distance is 100, 84.375, 50, 15.625 and 0%. Finite profiles reach zero at their edge. Overlap must respect hard constraints.

### 9.8 Multiple curves

Requires FR-BIND-001 and FR-DEF-001.

| ID | Release · priority | Requirement |
|---|---|---|
| FR-DEF-019 | 0.5 · Must | Support multiple active curves |
| FR-DEF-020 | 0.5 · Must | Compute one common deformation |
| FR-DEF-021 | 0.5 · Must | Preserve existing compatible targets |
| FR-DEF-022 | 0.5 · Must | Blend overlapping regions smoothly |
| FR-DEF-023 | 0.5 · Must | Make equivalent configurations independent of editing order |
| FR-DEF-024 | 0.5 · Must | Use Hard Constraints by default |
| FR-DEF-025 | 1.5 · Should | Allow explicit Soft Constraints with visible residual errors |
| FR-DEF-026 | 0.5 · Must | Detect incompatible requests |
| FR-DEF-027 | 1.0 · Must | Highlight conflicting locations and curves |
| FR-DEF-028 | 0.5 · Must | Preserve the last valid deformation |
| FR-DEF-029 | 1.5 · Should | Link intersections explicitly and update both targets on movement |

Surrounding displacement may change while corrected features stay on target. Conflicting destinations for the same original point must block full-resolution export and Apply. Explain affected curves and permit correction. Never silently relax hard constraints.

### 9.9 Protection

| ID | Release · priority | Requirement |
|---|---|---|
| FR-PROT-001 | 0.5 · Must | Create Protection Curves |
| FR-PROT-002 | 0.5 · Must | Convert existing curves |
| FR-PROT-003 | 0.5 · Must | Maintain zero displacement along protected curves |
| FR-PROT-004 | 1.0 · Must | Fixed Protection Masks |
| FR-PROT-005 | 1.0 · Must | Brush editing |
| FR-PROT-006 | 1.0 · Must | Polygon protection |
| FR-PROT-007 | 1.0 · Should | Rectangles and ellipses |
| FR-PROT-008 | 1.0 · Should | Import Photoshop selection where feasible |
| FR-PROT-009 | 1.0 · Should | Feather outside protected core |
| FR-PROT-010 | 2.0+ · Should | Rigid protection permits translation and rotation |
| FR-PROT-011 | 2.0+ · Should | Similarity protection also permits uniform scaling |

### 9.10 Boundaries

| ID | Release · priority | Requirement |
|---|---|---|
| FR-DEF-030 | 0.5 · Must | Fixed image borders by default where feasible |
| FR-DEF-031 | 1.0 · Must | Transparent exposed areas where supported |
| FR-DEF-032 | 1.0 · Should | Background Color |
| FR-DEF-033 | 1.0 · Should | Extend nearest border pixels |
| FR-DEF-034 | 1.0 · Should | Mirror content |
| FR-DEF-035 | 1.0 · Should | Auto Crop with preview |
| FR-DEF-036 | 1.0 · Must | Highlight exposed areas |

### 9.11 Validity

| ID | Release · priority | Requirement |
|---|---|---|
| FR-DEF-037 | 0.5 · Must | Detect foldovers |
| FR-DEF-038 | 0.5 · Must | Reject invalid numbers |
| FR-DEF-039 | 1.0 · Must | Detect excessive stretching and compression |
| FR-DEF-040 | 1.0 · Must | Classify as information, warning or blocking error |
| FR-DEF-041 | 1.0 · Must | Offer explicit Auto-adjust Influence |
| FR-DEF-042 | 0.5 · Must | Prevent invalid output |

Never silently change manual radii. Warn before accepting excessive but valid distortion.

### 9.12 Visualization

| ID | Release · priority | Requirement |
|---|---|---|
| FR-VIS-001 | 0.5 · Must | Show dashed Source Curves, hidden by default while editing |
| FR-VIS-002 | 0.5 · Must | Show solid Target Curves |
| FR-VIS-003 | 1.0 · Must | Display translucent influence regions |
| FR-VIS-004 | 0.5 · Must | Deformation Grid |
| FR-VIS-005 | 1.5 · Should | Displacement Heatmap |
| FR-VIS-006 | 1.5 · Should | Distortion Heatmap |
| FR-VIS-007 | 1.5 · Could | Displacement Vectors |
| FR-VIS-008 | 1.0 · Must | Show conflicts in red |
| FR-VIS-009 | 0.5 · Must | Temporarily hide all overlays |
| FR-VIS-010 | 1.0 · Must | Configure colors, opacity, visibility and thickness independently |

Use solid unbound lines, green protection indicators, highlighted selection, square anchors filled when selected, circular handles with arms, crosshair pivot and contrasting outlines. Allow selected-only anchor display. Exclude overlays from output.

### 9.13 Interface

| ID | Release · priority | Requirement |
|---|---|---|
| FR-UI-001 | 0.5 · Must | Dedicated editing window |
| FR-UI-002 | 0.5 · Must | Main Canvas |
| FR-UI-003 | 0.5 · Must | Left Toolbar |
| FR-UI-004 | 1.0 · Must | Contextual top Options Bar |
| FR-UI-005 | 0.5 · Must | Curve Panel |
| FR-UI-006 | 0.5 · Must | Properties Panel |
| FR-UI-007 | 1.0 · Must | Preview Panel |
| FR-UI-008 | 1.0 · Should | Status bar with coordinates and contextual help, current zoom percentage in the Zoom heading |
| FR-UI-009 | 0.5 · Must | Product-specific final output (Export full resolution or Apply), Cancel and Reset |
| FR-UI-010 | 1.0 · Must | Collapsible panels |
| FR-UI-011 | 1.0 · Should | Dark and light themes |
| FR-UI-012 | 1.0 · Must | High-DPI scaling |
| FR-UI-013 | 1.0 · Should | Persist panel positions and preferences |
| FR-UI-014 | 1.0 · Should | Reset Preferences |
| FR-UI-015 | 0.5 · Must | English interface |
| FR-UI-016 | 2.0+ · Could | Localization |
| FR-UI-017 | 1.0 · Must | Rename curves |
| FR-UI-018 | 1.0 · Must | Individual colors |
| FR-UI-019 | 0.5 · Must | Toggle visibility |
| FR-UI-020 | 1.0 · Must | Toggle activation |
| FR-UI-021 | 1.0 · Must | Lock editing |
| FR-UI-022 | 1.0 · Must | Duplicate |
| FR-UI-023 | 1.0 · Must | Reorder display only |
| FR-UI-024 | 1.0 · Must | Multi-select |
| FR-UI-025 | 1.0 · Must | Group |
| FR-UI-026 | 1.0 · Must | Toggle groups |
| FR-UI-027 | 1.0 · Must | Indicate binding, protection and conflict state |
| FR-UI-028 | 1.0 · Must | Photoshop-inspired shortcuts |
| FR-UI-029 | 1.0 · Should | Customize shortcuts |
| FR-UI-030 | 1.0 · Must | Context menus |
| FR-UI-031 | 1.0 · Should | Tooltips with shortcuts |

Hidden curves remain active and cannot be edited until shown. Disabled curves can be edited. Locks prevent edits while maintaining deformation.

M8.3 keeps F for Fit in the shared editor. Reserve a different shortcut for future Freehand work. The [editor shortcut reference](editor.md) describes the current bindings and text-entry exceptions. F1 shows commands for the current product.

Proposed keys pending host validation include V selection, A direct selection, P Bézier, L Polyline, M Magnetic, B protection brush, Z zoom, Backspace remove the last point while drawing, Ctrl-wheel zoom, Enter complete, Esc cancel, Delete remove, Ctrl+Z/Y undo/redo, Ctrl+D deselect, Ctrl+A select all, Ctrl+G group, Ctrl+H overlays and Tab panels.

### 9.14 Navigation and comparison

| ID | Release · priority | Requirement |
|---|---|---|
| FR-UI-032 | 0.5 · Must | Fit to window |
| FR-UI-033 | 0.5 · Must | Actual pixels at 100% |
| FR-UI-034 | 1.0 · Should | Zoom to selected geometry |
| FR-UI-035 | 0.5 · Must | Continuous pointer-centered zoom |
| FR-UI-036 | 1.0 · Should | Pan beyond borders |
| FR-UI-037 | 0.5 · Must | Pan with right-drag only and zoom while drawing |
| FR-UI-038 | 1.0 · Should | Restore prior viewport |
| FR-UI-039 | 1.0 · Should | Navigator |
| FR-UI-040 | 1.0 · Should | Optional pixel grid |
| FR-UI-041 | 1.0 · Should | Cursor Magnifier |
| FR-UI-042 | 0.5 · Must | Keep screen size of editing controls constant |
| FR-VIS-011 | 0.5 · Must | Hold to see original |
| FR-VIS-012 | 1.0 · Must | Toggle comparison |
| FR-VIS-013 | 1.0 · Must | Movable horizontal or vertical Split View |
| FR-VIS-014 | 1.0 · Should | Synchronized Side by Side |
| FR-VIS-015 | 1.0 · Should | Solo Preview of curve or group without losing state |

### 9.15 History

| ID | Release · priority | Requirement |
|---|---|---|
| FR-HIST-001 | 0.5 · Must | Undo |
| FR-HIST-002 | 0.5 · Must | Redo |
| FR-HIST-003 | 0.5 · Must | One history entry per completed drag |
| FR-HIST-004 | 1.0 · Must | History Panel |
| FR-HIST-005 | 1.0 · Must | Restore earlier editing configuration |
| FR-HIST-006 | 0.5 · Must | Minimize full-resolution copies |
| FR-HIST-007 | 1.0 · Should | One host undo operation where supported |

Include geometry, binding, source edits, transformations, parameters, masks, links and activation in history.

### 9.16 Persistence

| ID | Release · priority | Requirement |
|---|---|---|
| FR-SESSION-001 | 0.5 · Must | Save |
| FR-SESSION-002 | 0.5 · Must | Load |
| FR-SESSION-003 | 0.5 · Must | Use .curvewarp extension |
| FR-SESSION-004 | 0.5 · Must | Version format |
| FR-SESSION-005 | 0.5 · Must | Identify original image |
| FR-SESSION-006 | 0.5 · Must | Warn of incompatible photographs |
| FR-SESSION-007 | 0.5 · Must | Preserve editable configuration |
| FR-SESSION-008 | 1.0 · Must | Recovery checkpoints |
| FR-SESSION-009 | 1.0 · Should | Configurable recovery intervals |
| FR-SESSION-010 | 1.0 · Must | Flag unsaved edits |
| FR-SESSION-011 | 1.0 · Must | Confirm discarding work |
| FR-SESSION-012 | 1.0 · Must | Recover last valid configuration |

FR-SESSION-001 through FR-SESSION-012 apply to Desktop. Preserve dimensions, metadata needed for matching, correspondence, source and target geometry, handles, states, influence, protection, masks, links, groups, editing and rendering parameters. Exclude original pixels by default. Preserve previous valid save on interruption where possible. Reject unsupported versions safely.

### 9.17 Presets

| ID | Release · priority | Requirement |
|---|---|---|
| FR-SESSION-013 | 1.0 · Must | Export reusable presets |
| FR-SESSION-014 | 1.0 · Must | Apply to another photograph |
| FR-SESSION-015 | 1.0 · Must | Absolute pixel coordinates |
| FR-SESSION-016 | 1.0 · Must | Normalized coordinates |
| FR-SESSION-017 | 1.0 · Must | Scale to compatible dimensions |
| FR-SESSION-018 | 1.0 · Should | Reposition complete correction |
| FR-SESSION-019 | 1.0 · Should | Optionally omit masks |
| FR-SESSION-020 | 1.0 · Must | Warn about orientation and aspect ratio |

Reproduce mapping on aligned exposures. Semantic alignment of differently framed photographs is excluded.

### 9.18 Photoshop

| ID | Release · priority | Requirement |
|---|---|---|
| FR-HOST-001 | 0.1 · Must | Launch from CS6 |
| FR-HOST-002 | 0.1 · Must | Access active photograph |
| FR-HOST-003 | 0.1 · Must | Read supported pixels |
| FR-HOST-004 | 0.1 · Must | Return output |
| FR-HOST-005 | 0.5 · Must | Process Active Layer |
| FR-HOST-006 | 0.5 · Must | Apply to Current Layer |
| FR-HOST-007 | 1.0 · Should | New Layer as preferred default when supported |
| FR-HOST-008 | 1.0 · Should | New Document |
| FR-HOST-009 | 1.0 · Should | Merged Visible |
| FR-HOST-010 | 1.5 · Should | Smart Filter if feasible |
| FR-HOST-011 | 1.5 · Should | Selected Layers |
| FR-HOST-012 | 1.5 · Should | Associated masks |
| FR-HOST-013 | 0.1 · Must | Cancel without document changes |
| FR-HOST-014 | 0.1 · Must | Run the engine and editor independently of Photoshop |

FR-HOST-014 applies to the shared engine and Desktop. The other FR-HOST requirements apply to the add-in. Identify destructive modes and disable unsupported output options.

### 9.19 Automation

| ID | Release · priority | Requirement |
|---|---|---|
| FR-AUTO-001 | 0.1 · Must | Headless processing capability |
| FR-AUTO-002 | 0.1 · Must | Independent engine |
| FR-AUTO-003 | 2.0+ · Should | Photoshop Actions |
| FR-AUTO-004 | 2.0+ · Should | Command line |
| FR-AUTO-005 | 2.0+ · Should | Batch |
| FR-AUTO-006 | 2.0+ · Should | Programmatic API |
| FR-AUTO-007 | 2.0+ · Should | Python pipeline integration |

### 9.20 Curve Warp Desktop

| ID | Release · priority | Requirement |
|---|---|---|
| FR-AUTO-008 | 0.5 · Must | Deliver a standalone end-user application that runs without Photoshop, its plug-ins or the Adobe SDK |
| FR-DESK-001 | 0.5 · Must | Open supported local photographs and explain unsupported formats without losing the current session |
| FR-DESK-002 | 0.5 · Must | Save and reopen editable sessions against the matching original (FR-SESSION-001 through FR-SESSION-007) |
| FR-DESK-003 | 0.5 · Must | Export full-resolution PNG, TIFF and JPEG where supported. Preserve depth, alpha and ICC where representable and explain lossy conversions before export |
| FR-DESK-004 | 0.5 · Must | Publish only complete exports. Confirm replacement of an existing image. Preserve the source and previous export on cancellation or failure and allow retry |
| FR-DESK-005 | 1.0 · Must | Provide independent installation, update and removal without altering the Photoshop installation |

## 10. Non-functional requirements

Provisional v1.0 reference workload is 45 MP and up to ten moderately complex curves on an i7-9700, 32 GB, RTX 2060 6 GB, Windows 11 x64. Include CS6 x64 for add-in trials only. Record viewport, image, curves and acceleration. Favor responsive previews and final fidelity over render speed.

| ID | Release · priority | Requirement |
|---|---|---|
| NFR-PERF-001 | 1.0 · Target | Load under 3 s |
| NFR-PERF-002 | 1.0 · Target | Select anchor under 50 ms |
| NFR-PERF-003 | 1.0 · Target | Target at least 30 FPS |
| NFR-PERF-004 | 1.0 · Target | Minimum 15 FPS |
| NFR-PERF-005 | 1.0 · Target | Refined update under 500 ms |
| NFR-PERF-006 | 1.0 · Target | Final-quality visible area under 1 s |
| NFR-PERF-007 | 1.0 · Target | Final render under 15 s |
| NFR-PERF-008 | 1.0 · Target | Geometry Undo/Redo under 200 ms |
| NFR-PERF-009 | 1.0 · Target | Save without large masks under 1 s |
| NFR-PERF-010 | 1.0 · Must | Fast, Balanced (default) and High Quality |
| NFR-PERF-011 | 1.0 · Must | Progressive refinement |
| NFR-PERF-012 | 0.5 · Must | Cancel or discard obsolete preview work |
| NFR-PERF-013 | 1.0 · Must | Final-quality visible region at 100% |
| NFR-PERF-014 | 0.5 · Must | Separate preview and final quality |
| NFR-PERF-015 | 0.5 · Must | Multicore CPU |
| NFR-PERF-016 | 1.5 · Should | Optional GPU acceleration |
| NFR-PERF-017 | 1.5 · Should | Automatic capability detection |
| NFR-PERF-018 | 1.5 · Must | CPU fallback and manual GPU disabling |
| NFR-MEM-001 | 0.5 · Must | Avoid unnecessary full-resolution copies |
| NFR-MEM-002 | 1.0 · Must | Allocate progressively |
| NFR-MEM-003 | 1.0 · Should | Tile where appropriate |
| NFR-MEM-004 | 0.5 · Must | Release temporary resources promptly |
| NFR-MEM-005 | 0.5 · Must | Detect insufficient memory |
| NFR-MEM-006 | 1.0 · Should | Configurable budget |
| NFR-MEM-007 | 0.5 · Must | Preserve Photoshop resources during add-in use |
| NFR-MEM-008 | 1.0 · Should | Target under 2 GiB additional peak RAM for normal 45 MP RGB16 editing excluding host buffers |
| NFR-COMP-001 | 1.0 · Target | Optimize through 50 MP |
| NFR-COMP-002 | 1.0 · Target | Support through 200 MP with reduced performance |
| NFR-COMP-003 | 1.0 · Target | Best effort above 200 MP within host and memory limits |

## 11. Photographic quality

| ID | Release · priority | Requirement |
|---|---|---|
| NFR-QUAL-001 | 0.1 · Must | Immutable original throughout editing |
| NFR-QUAL-002 | 0.5 · Must | One final resampling from original |
| NFR-QUAL-003 | 0.5 · Must | No cumulative resampling |
| NFR-QUAL-004 | 0.5 · Must | Pixel-identical identity |
| NFR-QUAL-005 | 0.5 · Must | Preserve unaffected pixels exactly |
| NFR-QUAL-006 | 1.0 · Must | Preserve Fixed pixels exactly |
| NFR-QUAL-007 | 0.5 · Must | Preserve depth |
| NFR-QUAL-008 | 0.5 · Must | Preserve embedded ICC |
| NFR-QUAL-009 | 0.5 · Must | Avoid implicit color conversions |
| NFR-QUAL-010 | 0.5 · Must | Preserve supported transparency |
| NFR-QUAL-011 | 0.5 · Must | Align channels |
| NFR-QUAL-012 | 0.5 · Must | No 8-bit intermediate for 16-bit output |
| NFR-QUAL-013 | 0.1 · Should | Nearest Neighbor diagnostics |
| NFR-QUAL-014 | 0.5 · Must | Bilinear interactive |
| NFR-QUAL-015 | 0.5 · Must | Bicubic refined |
| NFR-QUAL-016 | 1.0 · Must | Lanczos 3 candidate final default pending ringing and sharpness tests |
| NFR-QUAL-017 | 2.0+ · Should | Adaptive interpolation |
| NFR-QUAL-018 | 1.0 · Must | Anti-alias during compression |
| NFR-QUAL-019 | 0.5 · Must | Document RGB interpolation |
| NFR-QUAL-020 | 1.5 · Should | Optional Linear Light |
| NFR-QUAL-021 | 1.0 · Must | Test representative ICC profiles |
| NFR-QUAL-022 | 1.0 · Target | Subpixel coordinates |
| NFR-QUAL-023 | 1.0 · Target | Mean hard error ≤0.1 px |
| NFR-QUAL-024 | 1.0 · Target | Maximum hard error ≤0.5 px |
| NFR-QUAL-025 | 1.0 · Target | Horizontal and vertical angle error ≤0.01° |
| NFR-QUAL-026 | 1.0 · Target | Identity exact |
| NFR-QUAL-027 | 1.0 · Target | Zero accepted foldovers |
| NFR-QUAL-028 | 1.0 · Must | Preserve EXIF |
| NFR-QUAL-029 | 1.0 · Must | Preserve IPTC |
| NFR-QUAL-030 | 1.0 · Must | Preserve XMP |
| NFR-QUAL-031 | 1.0 · Must | Preserve GPS and copyright |
| NFR-QUAL-032 | 1.0 · Must | Preserve document resolution |
| NFR-QUAL-033 | 1.0 · Should | Preserve applicable layer metadata |
| NFR-QUAL-034 | 2.0+ · Could | Optional custom XMP with correction provenance |

Assess mapping independently of user tracing error at full resolution. Exact preservation precedes explicit output conversion or crop. Preserve metadata where host and output support it. CPU and GPU must agree within validated tolerances.

## 12. Compatibility

| ID | Description |
|---|---|
| NFR-COMP-004 | Windows 11 x64 primary |
| NFR-COMP-005 | Windows 10 x64 secondary |
| NFR-COMP-006 | CS6 x64 mandatory for the add-in only |
| NFR-COMP-007 | CS6 x86 excluded |
| NFR-COMP-008 | Recent Photoshop versions future |
| NFR-COMP-009 | macOS future |
| NFR-COMP-010 | Linux standalone outside initial scope |
| NFR-COMP-011 | RGB 8/16 v0.5 and 32-bit future |
| NFR-COMP-012 | Grayscale 8/16 v1.0 and 32-bit future |
| NFR-COMP-013 | CMYK 8/16 future, 32 excluded |
| NFR-COMP-014 | Lab 8/16 future, 32 excluded |

## 13. Reliability

| ID | Release · priority | Requirement |
|---|---|---|
| NFR-REL-001 | 0.1 · Must | Preserve source during preview |
| NFR-REL-002 | 0.1 · Must | Never commit partial output |
| NFR-REL-003 | 0.5 · Must | Validate before final rendering |
| NFR-REL-004 | 0.5 · Must | Reject unsupported modes gracefully |
| NFR-REL-005 | 0.5 · Must | Preserve edits after recoverable failures |
| NFR-REL-006 | 0.5 · Must | Allow cancellation |
| NFR-REL-007 | 0.5 · Must | Restore consistent state after cancel |
| NFR-REL-008 | 0.1 · Must | Reject invalid numerical values |
| NFR-REL-009 | 0.5 · Must | Explain geometry, file, host, memory, rendering and hardware errors |
| NFR-REL-010 | 1.0 · Should | Local diagnostics |
| NFR-REL-011 | 0.1 · Should | Investigate fault isolation |

## 14. Privacy, security and licensing

| ID | Release · priority | Requirement |
|---|---|---|
| NFR-SEC-001 | All · Must | Fully offline |
| NFR-SEC-002 | All · Must | No external account |
| NFR-SEC-003 | All · Must | Local image processing |
| NFR-SEC-004 | All · Must | No cloud dependency |
| NFR-SEC-005 | All · Must | Telemetry off by default |
| NFR-SEC-006 | All · Must | No mandatory background services |
| NFR-SEC-007 | All · Must | No automatic photo uploads |
| NFR-SEC-008 | All · Must | Exclude pixels from logs |
| NFR-SEC-009 | All · Must | Validate sessions and presets |
| NFR-SEC-010 | All · Must | Never execute imported instructions |
| NFR-LIC-001 |  | Prefer permissive licenses |
| NFR-LIC-002 |  | Maintain dependency inventory |
| NFR-LIC-003 |  | Document redistribution conditions |
| NFR-LIC-004 |  | Review restrictive licenses before adoption |
| NFR-LIC-005 |  | Avoid unnecessary proprietary runtimes |
| NFR-LIC-006 |  | Separate third-party components |

Version 0.5 is intended for the owner’s personal use of both products. Preserve future commercial options through separate components, dependency records, notices and source availability. [M9.3.5](m935.md) records the private recovery and acceptance plan. External distribution, whether free or paid, requires a separate decision and review.

## 15. Acceptance and validation

| ID | Description |
|---|---|
| AC-001 | Bind unchanged curve → identical initial pixels |
| AC-002 | Straighten synthetic horizon → within tolerance |
| AC-003 | Horizontal → correct orientation |
| AC-004 | Vertical → correct orientation |
| AC-005 | Two-point fit → reference positions preserved |
| AC-006 | Distant corrections → independent geometry |
| AC-007 | Compatible overlaps → both targets satisfied |
| AC-008 | Incompatible targets → conflict blocks full-resolution export and Apply |
| AC-009 | Reorder curves → equivalent mapping |
| AC-010 | Insert redundant anchors → unchanged geometry and fit |
| AC-011 | Protect region → unchanged fully protected pixels |
| AC-012 | Undo all → exact original |
| AC-013 | Cancel → host unchanged |
| AC-014 | Reload session → equivalent geometry and result |
| AC-015 | 16-bit input → no depth loss |
| AC-016 | Repeated edits → no cumulative degradation |
| AC-017 | Preview mode change → identical final output |
| AC-018 | Bind on preview → no visible jump |
| AC-019 | Cancel rendering → no partial output |
| AC-020 | Insufficient memory → controlled failure |
| AC-021 | Aligned exposure preset → identical mapping |
| AC-022 | Disable GPU → CPU succeeds |
| AC-023 | Foldover → reject |
| AC-024 | Final render → no overlays |
| AC-025 | Incompatible session → warn before use |
| AC-026 | Desktop on Windows without Photoshop or SDK → launch, edit, save, reopen and export offline |
| AC-027 | Cancel or fail Desktop export → source and existing destination unchanged, no partial output, retry succeeds |
| AC-028 | Matched RGB8 inputs, edits and sampling settings → identical lossless full-resolution samples and matching profile across products |
| AC-029 | Add-in Apply → one History operation, immediate Undo restores original samples, profile and document state |
| AC-030 | Install, update and remove Desktop alongside the add-in → add-in remains operational and saved user work survives |

Test grids, checkerboards, lines, sinusoids, arcs, intersections, gradients, edges and repetitive patterns. Preserve originals. Include horizons, mountains, castles, towers, facades, wide-angle scenes, foliage, reflections, night photos, panoramas and HDR. Compare geometry, pixel differences, unaffected areas, color, sharpness, artifacts, time and peak RAM. At v1.5 add HTML reports with originals, expected and actual images, differences, measurements and results.

Evaluate each product against its applicable Must requirements and mandatory scenarios before release. Validate shared changes in both products. Record any untested workflow explicitly. Document deferred Should items, compatibility, performance and limitations. Resolve critical corruption and data loss issues.

## 16. Release roadmap

The [development roadmap](roadmap.md) sequences engineering milestones. These version targets describe product acceptance. Passing a diagnostic milestone alone does not satisfy a release target.

| Version | Milestone | Exit evidence |
|---|---|---|
| 0.1 | Two independent proofs | Host round trip, standalone horizon and two-feature correction, validity, resource measurements and documented decisions |
| 0.5 | Two-product MVP for personal use | Desktop corrects, saves, reopens and exports without Photoshop. The add-in applies a real correction in CS6 with Undo. Verify equivalent output on common inputs |
| 1.0 | Production | Validate both product packages, independent Desktop installation and the applicable tracing, correction, persistence and quality workflows |
| 1.5 | Advanced | Validate variable influence, soft constraints, links, diagnostics and feasible integration extensions |
| 2.0+ | Extended | Prioritize automation, advanced geometry, protection, modes and distribution separately |

## 17. Technical investigations

| ID | Description |
|---|---|
| TI-001 | SDK prerequisites |
| TI-002 | Integration choice |
| TI-003 | Native editing window |
| TI-004 | Channel representation |
| TI-005 | Layer operations |
| TI-006 | History |
| TI-007 | Smart Filters |
| TI-008 | Deformation algorithms |
| TI-009 | Correspondence |
| TI-010 | Multiple constraints |
| TI-011 | Inverse mapping |
| TI-012 | Foldover detection |
| TI-013 | Interpolation |
| TI-014 | Edge detection |
| TI-015 | Large images |
| TI-016 | GPU |
| TI-017 | Color management |
| TI-018 | Session format |
| TI-019 | Fault isolation |
| TI-020 | Third-party licensing |

Compare MLS and line constraints, TPS, radial basis functions, meshes, ARAP and hybrid methods. Critical criteria are constraint fidelity, photographic quality, simultaneous corrections, continuity and validity. Then evaluate locality, stability, interactivity, inverse mapping, memory, licensing, complexity and acceleration.

## 18. Assumptions and open questions

Assume Windows x64 for both products, CS6 x64 for the add-in, mostly RGB, high-resolution 16-bit workflows and CPU-only operation as a supported path. Resolve these through experiments.

| ID | Description |
|---|---|
| OQ-001 | Which host interface works in CS6? |
| OQ-002 | Which deformation method wins? |
| OQ-003 | Can the geometric tolerances be met? |
| OQ-004 | How is Automatic Influence calculated? |
| OQ-005 | How are correspondences retained across edits? |
| OQ-006 | How are ambiguous inverse mappings handled? |
| OQ-007 | Which distortion levels warrant warnings? |
| OQ-008 | Which final interpolation best preserves detail? |
| OQ-009 | Which output modes work? |
| OQ-010 | Can memory and latency goals coexist? |
| OQ-011 | Which GPU backend is justified? |
| OQ-012 | Which archive structure should ship? |
| OQ-013 | Which dependency terms and delivery arrangements fit a future external release? See [M9.3.5](m935.md). |

## 19. Exploratory enhancements

Consider automatic horizons, intelligent architectural lines, protection suggestions, reconstruction of regular grids, reusable lens corrections, HDR and panorama integration, independent host adapters and cross-platform interfaces. Require separate prioritization.

## 20. References and maintenance

[Agent instructions](../AGENTS.md) · [Glossary](../glossary.md) · [Development roadmap](roadmap.md) · [Architecture](architecture.md) · [Algorithms](algorithms.md) · [Technology stack](tech-stack.md)

Future design, conventions, testing and decisions documents own detailed UI behavior, coding rules, test procedures and ADRs. Trace implementation and tests to stable IDs. Record revisions and benchmark evidence before changing targets.
