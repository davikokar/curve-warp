# Curve Warp | Software architecture

Revision 1.1 · 23 December 2026 · Shared architecture for two Windows products

[Product requirements](prd.md) · [Technology choices](tech-stack.md) · [Deformation mathematics](algorithms.md) · [Vocabulary](../glossary.md)

## 1. Process boundaries

Curve Warp Desktop and Curve Warp for Photoshop share one editor executable, the editing model and Curve Warp Engine. The [roadmap](roadmap.md) separates product targets from verified capabilities. [App.OnStartup](../managed/Desktop/App.xaml.cs) selects a workflow for the lifetime of the process.

| Boundary | Curve Warp Desktop | Curve Warp for Photoshop |
|---|---|---|
| Entry | Launch the application directly | Native CS6 x64 filter starts a supervised editor with `--photoshop` |
| Input | Local file snapshot and decoded original | Validated read-only host capture and document profile |
| Persistence | Desktop owns session files, source matching and export paths | Host owns the document. File commands stay unavailable during a host invocation |
| Output | Publish a complete new file and retain the session | Return validated pixels through the native filter. Only the filter calls Photoshop |
| Failure | Preserve prior files and allow retry after recoverable export errors | Reject invalid sessions without falling back to Desktop. Abort transfer and verify host rollback |

Package Desktop with its managed dependencies and documented Windows runtime requirements. It must start offline without a host, plug-in directory, Adobe SDK or development checkout. The add-in supplies its own compatible editor beside the filter. Keep installations independently serviceable. Test upgrades and removal with both installed. Share source and regression fixtures across packages. Use separate package manifests and keep verified backups outside plug-in discovery.

```mermaid
flowchart TD
  Host["Photoshop CS6"] --> Auto["Optional automation"]
  Auto --> Adapter["CurveWarp.8bf"]
  Host --> Adapter
  Adapter <-->|"Control pipe"| Bridge["Managed host session"]
  Adapter <-->|"Pixel maps"| Buffers["Input and output buffers"]
  Bridge --> App["Editing session"]
  File["Desktop file adapter"] --> App
  UI["Shared WPF editor"] <--> App
  App <--> Store["Desktop session files"]
  App --> Geometry["Curves and constraints"]
  Geometry --> Solver["Sparse solver adapter"]
  Solver --> Valid["Mapping validation"]
  Valid --> Renderer["Tile renderer"]
  Renderer --> Export["Desktop file export"]
  Buffers <--> Renderer
```

## 2. Ownership and dependency rules

| Logical module | Owns | Allowed dependencies |
|---|---|---|
| Core | Pixel descriptors, IDs, immutable values, results | Base runtime |
| Geometry | Cubics, projection, triangulation, spatial queries | Core |
| Deformation | Constraint analysis, active mesh, mapping and validity | Core, Geometry, numerical interfaces |
| Numerics.CSparse | Provider conversion, factor lifetime and solver diagnostics | Numerical interfaces and CSparse |
| Imaging | Pixel access, inverse sampling, tiles and boundary policies | Core and read-only mapping contract |
| Application | Commands, history, cancellation, preview revisions and commit | Domain interfaces |
| Persistence | Schema, migration, validation and atomic replacement | Core and session DTOs |
| Desktop | View models, input, display and composition | Application and selected adapters |
| IPC and Photoshop | Protocol and mapped-buffer lifetimes | Core and Windows IPC |
| Native plugin | Host callbacks, pixel exchange and host result codes | Adobe SDK and Windows |

Start with these as logical boundaries. Split assemblies when testing or deployment needs justify it. Never expose Adobe, WPF, Skia or numerical provider types through engine contracts. Future CLI and Python clients use the headless application services.

## 3. Session model

An EditingSession references an immutable OriginalImage and document descriptor. Its serializable state contains curve IDs, source and target cubics, correspondence knots, enabled and locked states, protection, groups, influence, reference points, pivot, strength, output settings and explicit links. Separate view state from geometry. Derived meshes, factors, GPU objects, process handles and temporary paths are disposable caches.

Each command produces a revision. Pointer-down begins a transaction, drag events update provisional state, pointer-up records one undo command and Escape restores its initial state. Store geometry deltas and changed mask tiles. Keep the latest valid mapping separate from any invalid draft. Block Apply while the displayed solution is stale or the draft has errors.

Binding in preview coordinates uses the accepted inverse mapping. Reject untraceable regions rather than selecting an arbitrary source. Edit Source shows original pixels, preserves the requested target and validates before accepting. A changed source or correspondence invalidates affected equations.

The [headless binding session](binding-history.md) captures source correspondence and initial targets against the accepted map without replacing it. Each edit solves all active targets in one original-coordinate domain. The session retains immutable bind maps for correspondence and exact restoration of the latest bind state. The renderer inverts only the current map and samples the original once. Initial protection defines the mesh. The [editor](editor.md) also accepts read-only protection on the current preview. It captures original correspondence and fixed destinations without changing the mesh, energy or accepted frame.

The standalone editor fixes the mesh perimeter to the original photo bounds throughout the session. Preview resolution and zoom do not change those bounds.

### Preparing the first target edit

The desktop may prepare a moving binding on a private session fork after Finish. Only an exact match of accepted session and immutable draft can transfer that task to an actual Bind. Bind independently validates and publishes the geometry. A different draft or a new protection layout with moving curves requires fresh preparation. No background result publishes a map, bitmap or history entry.

The worker constructs the fixed domain and constrained factor using the same engine method as a cold edit. Only the serial preview queue uses the resulting factor for a target solve. A superseded drag request cancels its own wait. Replacing the session or closing the window cancels obsolete work at the next cancellation point. A running sparse factorization may finish first. A failed preparation leaves normal validation and error reporting to the requested edit.

### Standalone history · v0.5-M1

The Drawing panel starts in Select. Draw line and Draw protection finish through the normal capture queue. Recording the completed trace separately from capture lets Undo recover editable geometry. Choosing Select during drawing leaves a completed trace unbound for refinement. Unbinding a listed feature retains the original role for Continue drawing. A former protection resumes with Draw protection. Clicking the broken link always binds as a movable curve. Reopening an unfinished polyline starts Draw line.

During extension the editor keeps the original edit state and the chosen end. A fresh automatic capture marks the adjacent pre-bind frame with the exact feature it added. Only that feature can resume directly while the frame is available. The editor temporarily restores the pre-bind frame and retains the captured frame for cancellation. Finish records the extension and captures the replacement. Esc restores the original frame or unbound trace. Both commands transfer sampling changes against the original state. Session files store an extension as a finished draft because refined curves can have tangent modes that the unfinished polyline format excludes.

[EditHistory](../managed/Editing/EditHistory.cs) keeps the most recent 50 commands with before and after states. Each references a shared [session checkpoint](../managed/Editing/Session.cs) plus selection, any unbound trace and, from M9.2, interpolation and anti-aliasing. Unfinished anchors use a temporary history until Finish or Cancel. Transfer only applied sampling changes to the main history without the temporary trace. Restore sampling controls under event suppression when publishing a checkpoint or opening a session. No session schema change is needed. This experiment uses immutable geometry snapshots in place of fine-grained deltas. Snapshots share unchanged features, the original photo, mesh, energy and captured correspondence. They retain accepted vertex positions and validation bounds, and omit rendered pixels, WPF objects and prepared constraint factors. The desktop keeps a single adjacent frame for immediate reversal.

The dispatcher owns the published and requested history positions. A move requests the destination checkpoint. Reuse an available frame or render its exact map from the original preview on the serial worker. Confirm the position only with successful publication of the matching revision. A newer request supersedes older work. Escape or a failed restore returns the cursor to the displayed position. Opening a photo invalidates pending work and clears both histories. History is local to one editor session. It does not define the persistence format or the host's Undo behavior.

### Existing curves · v0.5-M2

[Curve commands](../managed/Desktop/CurveCommands.cs) send geometry changes to the same revision queue as target drags. Select by the current feature index. Unbind removes only the solver constraint and retains the editable target in the same row. A feature's binding order records when it joined the solver. The solver index counts earlier bindings still active, excluding unbound rows. This lets a rebind append a fresh constraint without moving the row or changing its ID. Each eye toggles its row's visibility on the UI thread, sharing the map and pixels and retaining the current selection in both history checkpoints. Visibility is independent of constraint participation. Source display is a view setting. A command publishes its accepted session, raster and selection together. Failed or superseded commands create no history entry.

The lock targets its own row independently of selection and visibility in both products. The cycle is Bound, Protected, Unbound, Bound (FR-BIND-001/003, FR-PROT-002). Unbinding recomputes the remaining constraints. Refinement of unbound geometry shares the map and pixels. Rebinding captures the current inverse and starts with Full influence. Undo restores the prior checkpoint, including the former binding and radius.

The row bin and Delete shortcut share a confirmation step before scheduling removal (FR-BIND-005). The bin targets its own row, including hidden curves. Delete targets the selected row. Removing an earlier row shifts the selection index down by one to keep the same curve selected. Removing the selection selects the next curve if available, otherwise the preceding one.

The editing session holds an editable target and a separate source display trace per feature. Source evaluation continues to use the immutable engine binding. [Anchor types and parameter knots](../managed/Editing/Trace.cs) travel with the edited trace through history and session files. Each capture has a stable ID independent of its current row.

### Influence and standalone output · v0.5-M3

The editing session stores a nullable original-pixel radius per moving feature. Null selects Full. A radius change forks the engine, recomputes all active targets on the existing mesh, and publishes one validated revision through the preview queue. Checkpoints retain the settings and accepted mapping. The disposable constrained factor owns the influence plan. Session files preserve radius changes in capture order.

Two-point placement is provisional view state. Committing the projection uses the normal target transaction. The deformation grid samples the accepted forward map and never enters the raster. Standalone Apply preview encodes an accepted preview, including Approximate bends, to a sibling temporary file and publishes by move without replacement. Session cancellation releases editor state. Neither operation invokes a host callback or implements the final Apply protocol below.

## 4. Native interaction protocol

[M6b.1](m6b1.md) implements the cancellation-only connection trial with a native modal owner, a supervised editor process and a private control pipe. The pixel exchange and Apply phases below remain proposed. The separate PoC A binary still exercises its original tile operations.

[M6b.2](m6b2.md) isolates the host's rollback decision in a native-only diagnostic. The live controls passed. Checkpoint rollback was checked visually and through host state. [M6d.1](m6d1.md) subsequently verified exact samples at all five cancellation and filter error checkpoints for RGB8 and RGB16. Live callback failures remain unverified.

[M6c.1](m6c1.md) implements read-only RGB8 capture through an unnamed mapping and the CW02 control pipe. The editor owns a private immutable source after validation and releases shared storage before preview generation. Host output, identity return and Apply below remain proposed.

[M6c.2](m6c2.md) enables the existing editing session on that capture with the native launch option `--edit`. The control pipe still supports cancellation only. The editor never replaces the source, persists the session or exports captured pixels in this mode.

[M6d.2](m6d2.md) implements a one-shot CW03 diagnostic return for RGB8 using separate capture and output mappings. The native adapter waits for successful editor exit and verifies all pixels before requesting any output planes. Both untagged and tagged live RGB8 trials passed for diagnostic copy, inversion, Undo and interrupted transfer.

[M6d.3](m6d3.md) uses CW04 for photographic RGB8 Apply. A session-scoped attempt number identifies the frozen edit. The editor renders the immutable capture through the shared Desktop strip renderer, publishes only complete output and exits. Native validation covers the descriptor and full buffer digest before planar transfer. The single-use writer exits instead of waiting for a consumption acknowledgement. The broader design below describes the proposed reusable protocol.

[M6e](m6e.md) uses CW06. The adapter keeps the Photoshop filter rectangle and translates tile requests between document coordinates and local editor coordinates. A Background uses three channels. Editable transparency uses four straight RGBA channels. Only the adapter handles Photoshop planes and offsets. The editor converts RGBA8 to its BGRA8 representation and retains RGBA16 order. Both products share associated-color preview reduction and final resampling. The adapter checks the rectangle, layout and depth again before publishing.

[M6d.4](m6d4.md) uses CW05 for photographic RGB8 and RGB16. Metadata depth selects three packed bytes or three little-endian 16-bit words per pixel. The latter carry CS6 values 0–32768 in both directions. The editor expands the capture to immutable full-range words and uses that array for inspection and rendering. Only the preview and screen display use RGB8. The adapter verifies the completed digest and all host word values before requesting any Photoshop output.

CW05 startup budgets two packed buffers in available physical RAM and three in available commit, plus 128 MiB on each limit. Each buffer estimate includes the profile. The native adapter releases its capture handle on duplication. The editor unmaps the input and closes the last handle before building the preview. The output mapping reserves commit at startup but the writer first touches its pixels during Apply. Changing that order requires reassessing the budget. The managed capture and render checks still use current availability at their respective stages.

1. Inspect host mode, depth, selection, layer extent, origin, channels and large-coordinate support. Reject unsupported configurations before starting. Initially exercise an unselected opaque raster layer. Test masks and transparency separately.
2. Create session-unique, user-restricted pipe and memory mappings. Copy requested input tiles into a stable read-only editor view. Retain host pointers only within their documented lifetime.
3. Launch the editor from its known installation path. Negotiate protocol version and session ID. Transfer a bounded descriptor containing dimensions, stride, pixel format, channel order, sample maximum, alpha semantics, profile reference, origins and mapped lengths.
4. Validate sizes with checked arithmetic, verify map access, reject mismatched versions and refuse stale session IDs. Keep control messages separate from pixels. Use a handshake deadline and process-exit monitoring. Do not expire a healthy session because the photographer is inactive.
5. Keep host UI responsive using supported host callbacks. Forward cancellation and progress. Invoke Photoshop APIs only in their supported calling context.
6. On Apply, freeze the accepted revision, validate full resolution and render into a distinct output map. Publish Ready only after all writes finish. Verify revision, dimensions, completion and buffer bounds before returning pixels.
7. Acknowledge consumption before releasing shared resources. Handle cancel, process failure or pipe loss by aborting the filter. Verify host rollback even for a failure during tile transfer. If the automation wrapper created a temporary layer or document, restore the prior state.

```mermaid
sequenceDiagram
    participant H as Photoshop
    participant P as Filter
    participant E as Editor
    H->>P: Start filter
    P->>E: Hello and input descriptor
    E-->>P: Session accepted
    loop During editing
        E-->>P: State or progress
    end
    alt Valid Apply
        E->>P: Ready with revision
        P->>P: Validate output
        P->>H: Return tiles
        P-->>E: Consumed
    else Cancel or failure
        P->>H: Abort and restore
    end
```

A filter writes within its host-supplied output contract. New Layer, Merged Visible, New Document and output resizing require host orchestration or a separate export path. Auto Crop must not silently resize the host. Smart Filter persistence remains experimental.

## 5. Interactive computation

The [standalone editor slice](editor.md) exercises the application and display boundaries with WPF alone. Its provisional preview uses a single capped raster and original-coordinate geometry.

The UI thread captures input and schedules immutable snapshots. A bounded latest-request queue coalesces pointer movement. Issue cancellation when superseded. A solver that cannot interrupt must finish off the UI thread. Discard stale results by revision and dispose obsolete buffers only after active readers finish.

Separate preparation from repeated solves. A prepared system owns the variable ordering, source sampling, sparse coefficients and factorization. Reuse only when the inputs described in [the cache table](algorithms.md) agree. Serialize access per factorization unless the provider guarantees concurrent solves. Return constrained and intermediate residuals, triangle diagnostics, affected curve IDs and performance counters.

For a 45 MP photograph, trial a roughly 64 px preview mesh. After release, refine areas of curvature and the visible 100% region. Recompute globally where constraint coupling requires it. Apply always evaluates the final mapping against the original pixels. Compare full-resolution output with the refined preview.

## 6. Memory and image integrity

### Large-image export (M5d)

These rules supersede earlier buffer estimates and full-frame output paths. The desktop adapter reads the immutable file into one length-checked byte array in cancellable 1 MiB chunks. The full decoded raster remains necessary for arbitrary inverse sampling. During full export, cancel pending inspection work and drain its serial queue. Reuse a completed native decode only for the same photo object. Revalidate dimensions, layout, orientation and ICC from the snapshot even on a cache hit. Preserve the cache across export and retry while inspecting. Never feed corrected pixels or display conversions into the renderer.

Preflight caps packed size at Array.MaxLength. Let R be native bytes and B be the reusable [output strip](algorithms.md#strip-rendering--m5d). Budget one R for a new decode, another R for codecs, 3B for transient work and 32 MiB headroom. JPEG reserves another nine bytes per pixel for RGB8 staging and Windows encoding. Compare against the smaller of remaining managed allowance, available physical memory and available commit when GlobalMemoryStatusEx succeeds. These are estimates. Concurrent allocations, codecs, GPU resources, and free disk space can still cause failures.

[StripEncoder](../managed/Desktop/StripEncoder.cs) writes only the supported layouts. PNG emits non-interlaced RGB or RGBA with big-endian samples, horizontal Sub filtering, one zlib stream and CRC-protected chunks. Only embedded ICC is carried over. TIFF emits a classic little-endian directory, uncompressed chunky strips, decoded resolution, optional straight alpha and optional ICC. JPEG converts each native strip to the common full-frame RGB8 buffer for WPF quality 100. A confirmed white composite still happens at native precision.

Before packing, compute ordered SHA-256 digests over 256 KiB blocks of each lossless native strip with up to eight workers. After writing and flushing, WIC decodes into the same strip array. Verify the frame count, dimensions, channel layout, embedded profile bytes and every block digest including the short tail. JPEG checks profile, dimensions and readability. Publication retains the M5a exclusive sibling temporary file and non-replacing move. Check cancellation during snapshot reads, decoding, rendering, encoding and verification, and before publication. A synchronous codec, write or flush can defer cancellation. A process crash may leave a temporary file.

### Desktop display colors (M5c.3)

The WPF adapter owns ICC display. WIC decodes with IgnoreColorProfile. DisplayTransform uses the immutable snapshot and checks embedded profile bytes against the WIC context. The monitor with the largest window overlap supplies the device name. A temporary display DC yields its assigned profile via [GetICMProfileW](https://learn.microsoft.com/en-us/windows/win32/api/wingdi/nf-wingdi-geticmprofilew). Windows associations and calibration remain untouched. Movement and resize trigger a device check. Activation rechecks profile bytes and reuses the transform when unchanged.

A serial revision queue prepares the transform and frozen copies of the preview and original. A photo change, toggle or newer profile request cancels obsolete work. Until publication the editor can show the raw or previous preview with **ICC…**. A weak cache ties each converted preview to its source bitmap and transform. Edit workers prime that cache. Publication invalidates any pending inspection and schedules a new crop with the same immutable transform for all comparison frames. Native samples reach the display conversion after rendering. Only the final display copy is eight-bit. The reduced interactive raster remains eight-bit throughout.

Unsupported source profiles produce a visible unmanaged warning if the file can otherwise be opened. A missing, unreadable or unsupported monitor profile falls back to sRGB with a warning. Monitor profiles above 16 MiB are rejected. The source format checks and full export safety gates still apply. The transform, its roughly 4.7 MiB of lookup tables and the per-window switch stay outside session history, source hashes, export and the engine. A future Photoshop adapter must use the host display contract and avoid a second conversion.

### Transparent PNG and TIFF (M5c.2)

The desktop adapter accepts PNG truecolor with alpha (type 6), and a flattened TIFF with four interleaved unsigned samples and one explicit unassociated alpha (ExtraSamples = 2). These extend the opaque formats below. The native straight layouts are WIC Bgra32 for RGBA8 and Rgba64 for RGBA16. The engine treats the first three channels identically, retains their order and reads alpha last. A decoder layout mismatch fails before editing. The original encoded bytes determine depth and alpha on session replay. Version 1 preview hashes include the fourth channel for transparent inputs.

Preview reduction uses 32 source rows at a time and two accumulation rows. Open and session restoration check cancellation between strips and before publishing. The preview and inspection display use Bgra32. The surface paints a 12-DIP checkerboard behind the photo only. M5d replaces the original six-buffer estimate with a strip budget. It remains a heuristic. Native codec calls may defer cancellation.

PNG and uncompressed TIFF preserve straight samples and verify the native four-channel layout and all samples on readback. The existing ICC checks apply. JPEG requires confirmation and composites the native result over white in encoded RGB, quantizing once to RGB8 before quality-100 encoding. Preview export retains alpha at eight bits. Neither display backing nor overlays enter the result.

### Flattened RGB16 TIFF (M5c.1b)

[TiffDirectory](../managed/Desktop/TiffDirectory.cs) checks the classic TIFF header and primary image directory in the encoded snapshot before decoding. It reads both byte orders, checks entry counts and offsets, validates strip or tile extents and requires one top-left interleaved unsigned RGB image. It rejects additional directories, extra samples and [Photoshop ImageSourceData](https://download-cache.osgeo.org/libtiff/doc/TIFFphotoshop.pdf#page=11) (37724). Ordinary Photoshop image resources (34377) can occur on flattened files. Private metadata is not copied. Unrecognized vendor-specific structures are outside the guarantee.

WIC must expose one Rgb48 frame. When tag 34675 is present, the RGB ICC bytes must match a WIC color context. The PNG and TIFF adapters share the original snapshot, RGB8 interaction raster, version 1 session fingerprint, native-depth rendering and inspection. The encoder writes a new uncompressed TIFF with the decoded DPI and supported ICC. Before publication the adapter reopens it as TIFF, verifies one frame, dimensions, profile and every native sample, and checks cancellation. The same memory estimate and temporary-file protocol apply. File size and decoded raster are constrained by managed array limits. WIC owns compression decoding and can block cancellation until a codec call returns.

### Opaque RGB16 PNG (M5c.1)

The desktop adapter requires a single PNG with 16-bit truecolor IHDR and native WIC Rgb48 pixels. It checks unsupported metadata before admitting this new input. An embedded iCCP must expose one readable RGB context matching the decompressed profile. The immutable encoded snapshot supplies every full decode. Photo.Depth describes the source, while Photo.Original remains the capped RGB8 interaction raster. Version 1 archives still fingerprint the encoded bytes and verify the reconstructed RGB8 preview. Depth comes from the matching original. No machine-specific display state enters the hash.

The inspection worker caches a single native byte or ushort array. The engine renders each requested crop at source depth. Only the desktop adapter converts the three views to RGB8. Export captures the accepted state and can reuse the immutable native decode under the M5d rules.

PNG publication retains the M5a temporary-file protocol. Native RGB48 readback checks each strip using the M5d digests. WPF array offsets count elements and row strides count bytes. JPEG requires an explicit depth-loss confirmation for RGB16 input. M5c.3 handles display profiling. Photoshop transfer remains separate.

### Adaptive anti-aliasing · M5b.3

The window includes its anti-alias preference in the inspection request key. Changing it refreshes both the selected crop and the bicubic comparison. Each export captures the setting at launch. The engine derives the filter from the same triangle map for crops and full frames, reading the immutable source directly. No additional full-frame buffer, session field or history entry is needed.

### Interpolation comparison · M5b.2

The window owns the selected method, initially Catmull–Rom. Include it in the inspection request key and capture it when starting a full-resolution export. A nondefault inspection of a deformed photo also renders a Catmull–Rom crop from the same original. Hold-to-compare switches frozen bitmaps. The extra bitmap costs about 6 MiB of packed RGB8 for a 1920 × 1080 crop before WPF storage overhead. No comparison bitmap enters export, history or session replay. Version 1 archives and their bilinear hashes remain unchanged.

### Full-resolution inspection · M5b.1

At one physical screen pixel per image pixel or above, [Inspection](../managed/Desktop/Inspection.cs) clips the inverse viewport to the photograph and rounds out to integer pixel boundaries. At actual size the viewport origin snaps to device pixels. A separate serial preview queue waits 90 ms for movement to settle. A new photo, mapping or visible rectangle supersedes earlier work. The dispatcher publishes only the current revision. A pair of frozen original and corrected bitmaps makes comparison immediate. The surface draws overlays separately.

Decode one full native source on demand from the immutable snapshot and reuse it across pans, edits and export. Discard it below the threshold, on session changes and close. The worker renders only the visible destination with the same global triangle order, half-integer centers, boundary handling and selected kernel as export. It samples across crop boundaries from the complete source. A failed refinement retains the interactive preview. Inspection leaves geometry and session hashes unchanged. Only the original native decode can be shared with export.

### Standalone full-resolution export · M5a

[FullExport](../managed/Desktop/FullExport.cs) captures a settled session and uses the editor's cancellable background work gate. The desktop adapter decodes the immutable encoded snapshot at original dimensions, validates format and owns file I/O. Editing exposes read-only final validation. Engine owns [tile sampling](algorithms.md#standalone-final-rgb8-sampling--m5a) and has no WPF or host dependency. Version 1 session replay and the preview hash are unchanged.

M5a used full source and destination arrays and a six-raster allowance. M5d replaces that estimate and output layout as described above. Coverage remains tile-local, parallel rendering is capped at 12 workers and no dense inverse field is stored.

Both Desktop image exports use an exclusive, unique temporary file in the destination directory (FR-DESK-004). The final move publishes the result. Resolve the extension before prompting and reject the original photo path. A new destination uses a non-replacing move. Only explicit confirmation allows replacement. Recheck length, creation time and last write time before moving to detect changes during rendering. This metadata check cannot exclude concurrent changes between the check and the move. Rename guarantees depend on the filesystem. Photoshop publication is separate.

Two tightly packed 8192 × 5464 RGB16 maps require about 512 MiB combined. Track actual strides, alpha, tiles, mapped pages, solver factors and unmanaged allocations separately. Reserve space for the final render before accepting Apply. Do not allocate a full displacement image when triangle sampling suffices. Bound parallel tile work and release old factorizations before constructing very large replacements where possible.

Use the declared host sample maximum. Confirm the expected 0–32768 range with ramps. Keep native input unchanged and bypass numeric conversion wherever exact identity is required. Compare pixel values and profile metadata after a complete host round trip.

## 7. Persistence, recovery and privacy

### Unsaved edits and close decisions · M8.2

[UnsavedWork](../managed/Desktop/UnsavedWork.cs) compares the current immutable features with the last successfully saved or opened state. Undo restores the original feature array through its checkpoint. The comparison also covers the first anchor, draft, drawing phase of a trace, interpolation and anti-aliasing. It retains no additional rasters or solver factors. Pending radius input and unfinished reference placement require a decision. Selection, zoom, comparison, grid and overlay display alone do not count as edits. Changing an individual curve's visibility does.

Desktop saves the snapshot only after successful session publication. Opening a replacement still validates it before releasing the previous state. A cancelled picker, failed save or cancelled save stops the requested transition. Image export never advances the saved state. The in-window prompt disables the editor and leaves the dispatcher free to receive a Photoshop close request. Host cancellation, explicit discard and completed Apply bypass that prompt. This implements FR-SESSION-010/011 and FR-HOST-013 without a format or protocol change. It does not provide crash recovery.

### Standalone session files · v0.5-M4

[SessionFile](../managed/Editing/SessionFile.cs) writes versions 2 and 3 and reads versions 1 through 3 of the offline `.curvewarp` ZIP format (FR-SESSION-001–007, AC-014/025). [Desktop commands](../managed/Desktop/SessionFiles.cs) own file selection, replacement confirmation and background cancellation.

Custom names require at least version 3 (FR-UI-017). It wraps the version 2 payload in `Correction` alongside `Names` keyed by active feature ID and a nullable `DraftName` for the unbound trace. Validate unique IDs and single-line names before replay. Apply names after geometry replay so renaming consumes no geometry records. Both editors record rename checkpoints while sharing the accepted map and bitmap.

Version 2 wraps the version 1 configuration in `Editor` inside `curves.json`. Its two required siblings are `Interpolation` (one of `catmull-rom`, `bilinear`, `mitchell`, `lanczos3`) and a boolean `AntiAlias`. The manifest data hash covers all three. The reader validates the settings before reconstruction. Desktop updates the controls only after successful verification. Version 1 opens with an explicit notice and fixed Catmull–Rom and anti-aliasing on defaults, independent of earlier window settings.

- `manifest.json` records schema version, original basename, original and preview dimensions, error bound and SHA-256 checksums of the original encoded bytes, configuration, rebuilt features and RGB8 or RGBA8 preview. Synthetic fixtures without encoded files use original raster bytes. Checksums detect discrepancies but do not authenticate the author. Desktop first checks the open photo. If it does not match, the validated basename identifies one candidate beside the session (FR-DESK-002). The editor skips directories and reparse points, verifies dimensions and fingerprint, and reuses the verified photo snapshot for replay. A missing, unreadable or mismatched candidate falls back to the original picker.
- Version 4 uses the version 3 envelope when geometry contains Unbind, Refine or Rebind. Validate transitions by feature ID and replay them in order. Versions 1 through 3 remain readable, including legacy Unlock records.
- `curves.json` records cubic geometry in original pixels, parameter knots, tangent modes, protection, influence, hidden IDs, selection, unbound work and display flags. A curve captured on a corrected preview depends on the inverse map at that point. The source display trace alone cannot reproduce it. Immutable geometry records rebuild each capture through the ordinary solver. Capture IDs are one-based record positions. Consecutive absolute targets for the same curve collapse into one. Undo checkpoints share the record list so branching saves the current correction.
- Earlier geometry, including deleted curves, may remain in the file while other curves exist. Removing the last feature clears the records. The file excludes photo pixels, full paths, meshes, factors, Undo/Redo stacks and viewport position. Reopening starts a fresh history. The strict reconstruction checks can reject files across changes to the solver, decoder or serialization. Cross-version migration remains open.

For NFR-SEC-009/010 the reader accepts exactly two entries in memory and extracts no paths. Limits are 4 KiB for the manifest, 8 MiB for configuration, 8 MiB plus 64 KiB for the archive, JSON depth 20, 512 geometry records, 64 simultaneous curves, 1,024 parts per stored trace and 16,384 stored parts overall. It checks finite values, coordinate bounds, continuity, knots, IDs and references. Unknown fields, duplicate keys and unsupported versions fail before reconstruction. Imported data can only describe the fixed set of geometry changes.

M9.1 retains the version 2 format and the import limits above. Desktop checks record, active curve, trace and cumulative segment budgets on candidate edits before publication, including unbound geometry. Split records store a parameter, so the materialized path also needs a per-trace check. Photoshop does not impose Desktop replay limits on its corrections.

A mode-only command changes tangent metadata without moving any control point. For new edits, compact only the trailing run of mode-only records. Replace earlier records for the same curve with its final mode state, dropping the change if the stored baseline matches exactly. A new binding, target, split or other operation ends this run. Binding IDs depend on record positions, so never compact through an intervening binding. Keep the baseline trace in memory only. Replay existing files in their original order and verify their original feature and pixel hashes before permitting new edits. Undo checkpoints retain their own immutable record lists.

Save flushes a new sibling temporary file, reads it back and rebuilds the correction before moving it into place with replacement only when requested. Atomic replacement depends on the filesystem. Open constructs a separate candidate and checks the error bound and both reconstructed hashes before publishing on the dispatcher. Cancellation is cooperative between operations and inside cancellable solves. Longer capture sequences increase save and open time. Recovery checkpoints, presets, masks and explicit orientation and profile handling remain future work.

## 8. Integration acceptance

| Trial | Observable evidence required |
|---|---|
| Host discovery | CS6 lists the x64 filter and reports correct dimensions and depth |
| Round trip | Identity byte comparison, inversion, Undo and Cancel on disposable 8/16-bit documents |
| Desktop | Start the packaged application without Photoshop or SDK. Edit two features and protect a third, save, reopen, cancel export and retry (AC-026/027) |
| Cross-product parity | Compare equivalent mapping, original samples, sampling settings and profile on a lossless export and CS6 output (AC-028) |
| Coexistence | Install, upgrade and remove Desktop while preserving add-in operation and user work (AC-030) |
| IPC | Kill editor during editing and while producing output. Host remains usable with original content |
| Automation | Apply retains one corrected copy. Cancel restores layer stack, selection and active layer. Record history behavior |
| Large image | Verify 45 MP and width above 32,767, including row strides and offsets |
| Fidelity | Compare rendered tiles at seams, boundaries, transparent edges and protected regions |

The [PoC A log](poc-a.md) records CS6 discovery, metadata, exact identity, inversion, immediate Undo and pre-transfer Cancel on two flat RGB8/16 fixtures. See [M6d.1](m6d1.md) and [M6d.2](m6d2.md) for diagnostic rollback evidence, [M6d.3](m6d3.md) and [M6d.4](m6d4.md) for live photographic Apply, and [M7](m7.md) for offline packaged Desktop acceptance.
