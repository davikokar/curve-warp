# Version 0.5 mandatory requirement matrix

[M9 findings, evidence and release plan](m9.md) · [PRD](prd.md) · [M9.4 personal acceptance](m94.md), 30 December 2026 · Desktop M9.3.1 and Photoshop filter M9.3.3

Covered means the implementation and available evidence support the stated requirement within documented limits. Partial means a specific acceptance gap remains. This is a review of evidence, not a fresh test of each row. Shared implementation is counted once. The methods and trial names below resolve through the evidence index in the M9 report.

## 0.5 · Must

| ID | PRD requirement | Applies to | Assessment | Evidence or limitation |
|---|---|---|---|---|
| FR-CURVE-001 | Create open polylines through successive anchors | Both | Covered | Editor.AddAnchor creates consecutive Cubic.Line segments. A separate tool is unnecessary. |
| FR-CURVE-002 | Connect consecutive points with straight segments | Both | Covered | Editor.AddAnchor creates consecutive Cubic.Line segments. A separate tool is unnecessary. |
| FR-CURVE-003 | Create cubic Béziers interactively | Both | Covered | Trace.DragControl and Editor.UpdateDrag edit cubic controls before and after binding. |
| FR-CURVE-011 | Insert anchors without changing shape or correspondence | Both | Covered | Trace.Insert and Session.Insert split the parameter interval. Program checks the same map and bytes. |
| FR-CURVE-012 | Remove anchors while minimizing shape change | Both | Covered | Trace.Remove fits two spans by least squares with fixed ends. Unbind before trimming endpoints. |
| FR-CURVE-013 | Move individual anchors | Both | Covered | Trace.DragControl and Editor.UpdateDrag edit cubic controls before and after binding. |
| FR-CURVE-014 | Edit Bézier handles | Both | Covered | Trace.DragControl and Editor.UpdateDrag edit cubic controls before and after binding. |
| FR-CURVE-015 | Support Corner, Smooth and Symmetric anchors | Both | Covered | Trace.ConvertJoin and DragControl implement interior join modes. See CurveCommands.AnchorMenu. |
| FR-CURVE-016 | Convert anchor types | Both | Covered | Trace.ConvertJoin and DragControl implement interior join modes. See CurveCommands.AnchorMenu. |
| FR-CURVE-019 | Move entire curve | Both | Covered | Editor.UpdateDrag translates the trace as a unit. |
| FR-CURVE-021 | Position with subpixel precision independent of zoom | Both | Covered | Viewport.Image maps pointer positions to double precision original coordinates. |
| FR-BIND-001 | Bind a completed curve | Both | Covered | Session.Bind records independent geometry and retains the current pixels. CaptureTrial checks identity. |
| FR-BIND-002 | Maintain independent source and target | Both | Covered | Session.Bind records independent geometry and retains the current pixels. CaptureTrial checks identity. |
| FR-BIND-003 | Unbind and remove the contribution | Both | Covered | CurveCommands uses Session.Delete for both actions. Unbind additionally returns the editable draft. |
| FR-BIND-004 | Reset target to source while bound | Both | Covered | ResetTarget returns to captured source coordinates without removing the binding. |
| FR-BIND-005 | Delete curve and contribution | Both | Covered | CurveCommands uses Session.Delete for both actions. Unbind additionally returns the editable draft. |
| FR-STR-001 | Best fit minimizing squared perpendicular distances with uniform arc-length weighting | Both | Covered | Trace.Straighten integrates length-weighted moments over subdivided chords. See the fit tests in Program. |
| FR-STR-003 | Straighten through two distinct draggable reference positions anywhere on the curve | Both | Covered | ReferenceCommand and PlaceReference constrain two points along the trace. Through rejects collapse. |
| FR-STR-004 | Straighten horizontally to 0° | Both | Covered | Trace.Straighten projects onto axis directions. Horizontal also ran live in CS6. |
| FR-STR-005 | Straighten vertically to 90° | Both | Covered | Trace.Straighten projects onto axis directions. Horizontal also ran live in CS6. |
| FR-TRANS-001 | Translate target | Both | Covered | UpdateDrag and Session.Edit translate a bound target with the source retained. |
| FR-TRANS-007 | Default to perpendicular projection where valid | Both | Covered | Trace projects along the normal and rejects reversal. Alternative correspondence is later scope. |
| FR-DEF-001 | Fixed Influence Radius | Both | Covered | CommitRadius and SetRadius accept positive original-pixel values or Full. M9.1 verified pending text retention in both products. |
| FR-DEF-004 | Radius in pixels | Both | Covered | CommitRadius and SetRadius accept positive original-pixel values or Full. M9.1 verified pending text retention in both products. |
| FR-DEF-008 | Smooth Falloff by default | Both | Covered | InfluencePlan uses smoothstep and distances to finite segments with clamped endpoints. |
| FR-DEF-016 | Rounded endpoint influence by default | Both | Covered | InfluencePlan uses smoothstep and distances to finite segments with clamped endpoints. |
| FR-DEF-019 | Support multiple active curves | Both | Covered | BezierSession solves active rows jointly and rechecks every target. Program tests two bends and a guard. |
| FR-DEF-020 | Compute one common deformation | Both | Covered | BezierSession solves active rows jointly and rechecks every target. Program tests two bends and a guard. |
| FR-DEF-021 | Preserve existing compatible targets | Both | Covered | BezierSession solves active rows jointly and rechecks every target. Program tests two bends and a guard. |
| FR-DEF-022 | Blend overlapping regions smoothly | Both | Covered | InfluencePlan blends smooth weights in the common solve. Overlap fixtures pass. Visual smoothness remains scene-dependent. |
| FR-DEF-023 | Make equivalent configurations independent of editing order | Both | Covered | Program reverses edits and overlapping bindings. Compare equivalent frozen sources, not new traces on different previews. |
| FR-DEF-024 | Use Hard Constraints by default | Both | Covered | Hard rows are checked to 1e-7 original px. See the continuous tolerance decision in finding E. |
| FR-DEF-026 | Detect incompatible requests | Both | Covered | Incompatible rows reject edits. See finding E for identifying the other affected curves. |
| FR-DEF-028 | Preserve the last valid deformation | Both | Covered | Editor retains the accepted frame after rejection. Failed structural commands retain the previous state. |
| FR-PROT-001 | Create Protection Curves | Both | Covered | Session.Bind with protection and Session.Protect capture the accepted frame. |
| FR-PROT-002 | Convert existing curves | Both | Covered | Session.Bind with protection and Session.Protect capture the accepted frame. |
| FR-PROT-003 | Maintain zero displacement along protected curves | Both | Covered | Protection budget is 0.002 original px along the trace. No further motion relative to capture. See editor trials. |
| FR-DEF-030 | Fixed image borders by default where feasible | Both | Covered | Boundary vertices stay pinned in the production mesh. |
| FR-DEF-037 | Detect foldovers | Both | Covered | BezierSession and mapping validation reject invalid geometry. Program includes reversal and invalid-number cases. |
| FR-DEF-038 | Reject invalid numbers | Both | Covered | BezierSession and mapping validation reject invalid geometry. Program includes reversal and invalid-number cases. |
| FR-DEF-042 | Prevent invalid output | Both | Covered | Invalid draft gates plus ValidateFinal in FullExport and HostApply. See AC-008. |
| FR-VIS-001 | Show dashed Source Curves, hidden by default while editing | Both | Covered | Surface draws dashed sources on request and solid targets. SetPhoto clears ShowSources. |
| FR-VIS-002 | Show solid Target Curves | Both | Covered | Surface draws dashed sources on request and solid targets. SetPhoto clears ShowSources. |
| FR-VIS-004 | Deformation Grid | Both | Covered | Surface.DrawGrid and overlay suppression are view-only. Ctrl+H passed live. |
| FR-VIS-009 | Temporarily hide all overlays | Both | Covered | Surface.DrawGrid and overlay suppression are view-only. Ctrl+H passed live. |
| FR-UI-001 | Dedicated editing window | Both | Covered | Editor.xaml and Surface define the workspace. WorkspaceTrial and live compact tests cover reachability. |
| FR-UI-002 | Main Canvas | Both | Covered | Editor.xaml and Surface define the workspace. WorkspaceTrial and live compact tests cover reachability. |
| FR-UI-003 | Left Toolbar | Both | Covered | Editor.xaml and Surface define the workspace. WorkspaceTrial and live compact tests cover reachability. |
| FR-UI-005 | Curve Panel | Both | Covered | Editor.xaml and Surface define the workspace. WorkspaceTrial and live compact tests cover reachability. |
| FR-UI-006 | Properties Panel | Both | Covered | Editor.xaml and Surface define the workspace. WorkspaceTrial and live compact tests cover reachability. |
| FR-UI-009 | Product-specific final output (Export full resolution or Apply), Cancel and Reset | Both | Covered | Desktop FullExport and Photoshop HostApply have separate exit and reset controls. M8.3 live checks. |
| FR-UI-015 | English interface | Both | Covered | Editor.xaml, Shortcuts and native prompts use English. System dialogs follow Windows. |
| FR-UI-019 | Toggle visibility | Both | Covered | ToggleVisibility preserves contribution. Hidden paths are excluded from editing. |
| FR-UI-032 | Fit to window | Both | Covered | Fit and Actual use display DPI. ZoomTrial tests return to 100% from both directions. |
| FR-UI-033 | Actual pixels at 100% | Both | Covered | Fit and Actual use display DPI. ZoomTrial tests return to 100% from both directions. |
| FR-UI-035 | Continuous pointer-centered zoom | Both | Covered | Viewport.Zoom, CanvasInput and WorkspaceTrial cover pointer zoom and pan during a draft. |
| FR-UI-037 | Pan and zoom while drawing | Both | Covered | Viewport.Zoom, CanvasInput and WorkspaceTrial cover pointer zoom and pan during a draft. |
| FR-UI-042 | Keep screen size of editing controls constant | Both | Covered | Surface uses fixed screen-space dimensions independent of image zoom. Physical DPI checks remain. |
| FR-VIS-011 | Hold to see original | Both | Covered | CanvasInput and Surface display the original. WorkspaceTrial checks deactivation. |
| FR-HIST-001 | Undo | Both | Covered | M9.2 mixed interpolation, anti-aliasing and geometry history passed in Desktop and live CS6 at both depths. See B. |
| FR-HIST-002 | Redo | Both | Covered | M9.2 mixed interpolation, anti-aliasing and geometry history passed in Desktop and live CS6 at both depths. See B. |
| FR-HIST-003 | One history entry per completed drag | Both | Covered | EndDrag and pending transactions group a drag. ApplyTrial undoes the correction in one step. |
| FR-HIST-006 | Minimize full-resolution copies | Both | Covered | EditHistory uses 50 checkpoints and Session.Capture retains geometry without full-resolution frames. |
| FR-SESSION-001 | Save | Desktop | Covered | M9.1 save-limit and safe retry trials passed. The previous verified file survives failed replacement. |
| FR-SESSION-002 | Load | Desktop | Covered | SessionFile.Open and Restore validate v2 and migrate v1. SamplingTrial covers malformed inputs. |
| FR-SESSION-003 | Use .curvewarp extension | Desktop | Covered | SessionFilter and CheckExtension require the dedicated extension. |
| FR-SESSION-004 | Version format | Desktop | Covered | SessionFile.Open and Restore validate v2 and migrate v1. SamplingTrial covers malformed inputs. |
| FR-SESSION-005 | Identify original image | Desktop | Covered | SessionFile.Matches checks dimensions and original fingerprint. LoadSession warns and requests the original. |
| FR-SESSION-006 | Warn of incompatible photographs | Desktop | Covered | SessionFile.Matches checks dimensions and original fingerprint. LoadSession warns and requests the original. |
| FR-SESSION-007 | Preserve editable configuration | Desktop | Covered | M9.1 preserves replay within bounded sessions. Verified mode compaction, original M8.3 replay and sampling settings. |
| FR-HOST-005 | Process Active Layer | CS6 | Covered | Native Output returns one active target. Live layer isolation and Photoshop Undo passed. |
| FR-HOST-006 | Apply to Current Layer | CS6 | Covered | Native Output returns one active target. Live layer isolation and Photoshop Undo passed. |
| FR-AUTO-008 | Deliver a standalone end-user application that runs without Photoshop, its plug-ins or the Adobe SDK | Desktop | Covered | M8.3 offline guest launched with the private runtime and no Adobe installation. |
| FR-DESK-001 | Open supported local photographs and explain unsupported formats without losing the current session | Desktop | Covered | PhotoFile checks format and memory. Editor.Open stages a frame before replacing state. Negative codec trials. |
| FR-DESK-002 | Save and reopen editable sessions against the matching original (FR-SESSION-001 through FR-SESSION-007) | Desktop | Covered | M9.1 private-runtime and offline guest tests passed long-session replay, rejection at capacity and recovery. |
| FR-DESK-003 | Export full-resolution PNG, TIFF and JPEG where supported. Preserve depth, alpha and ICC where representable and explain lossy conversions before export | Desktop | Covered | M9.1 typed JPEG override verified with both choices and ICC readback. See supported format limits in the audit. |
| FR-DESK-004 | Publish only complete exports to new files. Preserve the source and allow retry after cancellation or recoverable failure | Desktop | Covered | FullExport verifies a temporary file before a no-overwrite move. DesktopPackageTrial covers cancellation and retry. |
| NFR-PERF-012 | Cancel or discard obsolete preview work | Both | Covered | PreviewQueue cancels obsolete work and publishes only the current revision. |
| NFR-PERF-014 | Separate preview and final quality | Both | Covered | Interactive raster, original-resolution inspection and separate final renderer. |
| NFR-PERF-015 | Multicore CPU | Both | Covered | FinalRenderer distributes bins with Parallel.For. No throughput guarantee implied. |
| NFR-MEM-001 | Avoid unnecessary full-resolution copies | Both | Covered | Strip export and inspection cache reuse. Host owns input/output transfers. JPEG requires a full frame. |
| NFR-MEM-004 | Release temporary resources promptly | Both | Covered | Queue cancellation, stream disposal and bridge cleanup. Repeated launch and recovery trials. |
| NFR-MEM-005 | Detect insufficient memory | Both | Covered | PhotoFile, PhotoExport and RgbCapture guard memory. See AC-020 for the pressure retest. |
| NFR-MEM-007 | Preserve Photoshop resources during add-in use | CS6 | Covered | Native bridge lifecycle and repeated CS6 launch evidence in M6d.4. No global host preference changes. |
| NFR-QUAL-002 | One final resampling from original | Both | Covered | Photo snapshot or captured samples feed each render. Edits change geometry without chaining corrected images. |
| NFR-QUAL-003 | No cumulative resampling | Both | Covered | Photo snapshot or captured samples feed each render. Edits change geometry without chaining corrected images. |
| NFR-QUAL-004 | Pixel-identical identity | Both | Covered | FinalRenderer copies identity and unaffected samples. Program and transparency trials check exact pixels before conversion. |
| NFR-QUAL-005 | Preserve unaffected pixels exactly | Both | Covered | FinalRenderer copies identity and unaffected samples. Program and transparency trials check exact pixels before conversion. |
| NFR-QUAL-007 | Preserve depth | Both | Covered | RGB16 paths use native samples to output. M8.3 live changed alpha included 32,769 CS6 values. |
| NFR-QUAL-008 | Preserve embedded ICC | Both | Covered | Display transforms stay separate. ICC bytes verified in Desktop replay and live PSDs. |
| NFR-QUAL-009 | Avoid implicit color conversions | Both | Covered | Display transforms stay separate. ICC bytes verified in Desktop replay and live PSDs. |
| NFR-QUAL-010 | Preserve supported transparency | Both | Covered | Straight alpha and hidden-color trials plus live transparent layers. JPEG flattens onto white by choice. |
| NFR-QUAL-011 | Align channels | Both | Covered | Shared sampling positions for channels. Independent numerical probes and matched samples in Apply trials. |
| NFR-QUAL-012 | No 8-bit intermediate for 16-bit output | Both | Covered | RGB16 paths use native samples to output. M8.3 live changed alpha included 32,769 CS6 values. |
| NFR-QUAL-014 | Bilinear interactive | Both | Covered | Renderer uses bilinear preview. Inspection uses Catmull–Rom by default with comparison and selectable kernels. |
| NFR-QUAL-015 | Bicubic refined | Both | Covered | Renderer uses bilinear preview. Inspection uses Catmull–Rom by default with comparison and selectable kernels. |
| NFR-QUAL-019 | Document RGB interpolation | Both | Covered | Editor and algorithms documents describe encoded RGB interpolation and separate ICC display. |
| NFR-REL-003 | Validate before final rendering | Both | Covered | Both final paths call Session.ValidateFinal before sampling. |
| NFR-REL-004 | Reject unsupported modes gracefully | Both | Covered | PhotoFile and native Capture reject unsupported input. See M6e mask, lock and selection tests. |
| NFR-REL-005 | Preserve edits after recoverable failures | Both | Covered | RunSessionWork keeps accepted state on failed writes. Recoverable cancellation and retry passed. |
| NFR-REL-006 | Allow cancellation | Both | Covered | Session work tokens and discard restore a consistent state. ApplyTrial exercises cancellation before handoff. |
| NFR-REL-007 | Restore consistent state after cancel | Both | Covered | Session work tokens and discard restore a consistent state. ApplyTrial exercises cancellation before handoff. |
| NFR-REL-009 | Explain geometry, file, host, memory, rendering and hardware errors | Both | Covered | M9.2 Desktop and live CS6 conflict recovery, staged memory and pipe failures, file recovery and display fallback checks. See E. |

## 0.1 · Must

| ID | PRD requirement | Applies to | Assessment | Evidence or limitation |
|---|---|---|---|---|
| FR-HOST-001 | Launch from CS6 | CS6 | Covered | Active document and supported samples through the CS6 filter and native Capture. M6e and M8.3. |
| FR-HOST-002 | Access active photograph | CS6 | Covered | Active document and supported samples through the CS6 filter and native Capture. M6e and M8.3. |
| FR-HOST-003 | Read supported pixels | CS6 | Covered | Active document and supported samples through the CS6 filter and native Capture. M6e and M8.3. |
| FR-HOST-004 | Return output | CS6 | Covered | Native Output returns one active target. Live layer isolation and Photoshop Undo passed. |
| FR-HOST-013 | Cancel without document changes | CS6 | Covered | M8.3 discard and earlier live M6e interrupted layer rollback. No new fault injection into CS6. |
| FR-HOST-014 | Run the engine and editor independently of Photoshop | Desktop | Covered | Independent editor and engine demonstrated in the offline Desktop package. |
| FR-AUTO-001 | Headless processing capability | Both | Covered | Engine and Trials run numerical/rendering work without Photoshop or user input. No public CLI required. |
| FR-AUTO-002 | Independent engine | Both | Covered | Engine and Trials run numerical/rendering work without Photoshop or user input. No public CLI required. |
| NFR-QUAL-001 | Immutable original throughout editing | Both | Covered | Photo snapshot or captured samples feed each render. Edits change geometry without chaining corrected images. |
| NFR-REL-001 | Preserve source during preview | Both | Covered | Original snapshot and read-only capture. M8.3 PSD and PNG source hashes unchanged. |
| NFR-REL-002 | Never commit partial output | Both | Covered | Desktop verified publication and native rollback. Earlier CS6 rollback diagnostics cover interrupted output. |
| NFR-REL-008 | Reject invalid numerical values | Both | Covered | Geometry validation, session reader and radius entry reject invalid numbers. |

## All · Must

| ID | PRD requirement | Applies to | Assessment | Evidence or limitation |
|---|---|---|---|---|
| NFR-SEC-001 | Fully offline | Both | Covered | Desktop offline guest and local host mapping. No Curve Warp login or remote processing dependency. |
| NFR-SEC-002 | No external account | Both | Covered | Desktop offline guest and local host mapping. No Curve Warp login or remote processing dependency. |
| NFR-SEC-003 | Local image processing | Both | Covered | Desktop offline guest and local host mapping. No Curve Warp login or remote processing dependency. |
| NFR-SEC-004 | No cloud dependency | Both | Covered | Desktop offline guest and local host mapping. No Curve Warp login or remote processing dependency. |
| NFR-SEC-005 | Telemetry off by default | Both | Covered | App and Bridge launch locally on demand. No production telemetry, photo upload or required service found. |
| NFR-SEC-006 | No mandatory background services | Both | Covered | App and Bridge launch locally on demand. No production telemetry, photo upload or required service found. |
| NFR-SEC-007 | No automatic photo uploads | Both | Covered | App and Bridge launch locally on demand. No production telemetry, photo upload or required service found. |
| NFR-SEC-008 | Exclude pixels from logs | Both | Covered | Production paths reviewed separately from disposable benchmark files. No pixel logging found. |
| NFR-SEC-009 | Validate sessions and presets | Both | Covered | SessionFile reads two bounded data entries with fixed schemas and replay operations. Presets are later scope. |
| NFR-SEC-010 | Never execute imported instructions | Both | Covered | SessionFile reads two bounded data entries with fixed schemas and replay operations. Presets are later scope. |
