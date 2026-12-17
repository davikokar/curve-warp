# Curve Warp | Software architecture

Revision 1.0 · 13 December 2026 · Proposed for the two v0.1 prototypes

[Product requirements](prd.md) · [Technology choices](tech-stack.md) · [Deformation mathematics](algorithms.md) · [Vocabulary](../glossary.md)

## 1. Process boundaries

The native x64 filter owns the Photoshop contract. An independent desktop executable owns interaction, computation and rendering. A script or automation adapter prepares document changes such as duplicating a layer. The same editor must launch with a standalone image source.

```mermaid
flowchart TD
  Host["Photoshop CS6"] --> Auto["Optional automation"]
  Auto --> Adapter["CurveWarp.8bf"]
  Host --> Adapter
  Adapter <-->|"Control pipe"| Bridge["Managed host session"]
  Adapter <-->|"Pixel maps"| Buffers["Input and output buffers"]
  Bridge --> App["Editing session"]
  File["Standalone file"] --> App
  UI["WPF and SkiaSharp"] <--> App
  App --> Store["Sessions and presets"]
  App --> Geometry["Curves and constraints"]
  Geometry --> Solver["Sparse solver adapter"]
  Solver --> Valid["Mapping validation"]
  Valid --> Renderer["Tile renderer"]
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

[EditHistory](../managed/Editing/EditHistory.cs) keeps the most recent 50 commands with before and after states. Each references a shared [session checkpoint](../managed/Editing/Session.cs) plus selection and any unbound trace. Unfinished anchors use a temporary history until Finish or Cancel. This experiment uses immutable geometry snapshots in place of fine-grained deltas. Snapshots share unchanged features, the original photo, mesh, energy and captured correspondence. They retain accepted vertex positions and validation bounds, and omit rendered pixels, WPF objects and prepared constraint factors. The desktop keeps a single adjacent frame for immediate reversal.

The dispatcher owns the published and requested history positions. A move requests the destination checkpoint. Reuse an available frame or render its exact map from the original preview on the serial worker. Confirm the position only with successful publication of the matching revision. A newer request supersedes older work. Escape or a failed restore returns the cursor to the displayed position. Opening a photo invalidates pending work and clears both histories. History is local to one editor session. It does not define the persistence format or the host's Undo behavior.

### Existing curves · v0.5-M2

[Curve commands](../managed/Desktop/CurveCommands.cs) send immutable changes to the same revision queue as target drags. Select by the current feature index. Removing a binding removes the matching feature and engine entry together. Unbind also returns the target to the single-trace editor. Visibility is independent of constraint participation. Source display is a view setting. A command publishes its accepted session, raster and selection together. Failed or superseded commands create no history entry.

The editing session holds an editable target and a separate source display trace per feature. Source evaluation continues to use the immutable engine binding. [Anchor types and parameter knots](../managed/Editing/Trace.cs) travel with the edited trace through history and session files. Each capture has a stable ID independent of its current row.

### Influence and standalone output · v0.5-M3

The editing session stores a nullable original-pixel radius per moving feature. Null selects Full. A radius change forks the engine, recomputes all active targets on the existing mesh, and publishes one validated revision through the preview queue. Checkpoints retain the settings and accepted mapping. The disposable constrained factor owns the influence plan. Session files preserve radius changes in capture order.

Two-point placement is provisional view state. Committing the projection uses the normal target transaction. The deformation grid samples the accepted forward map and never enters the raster. Standalone Apply preview encodes an accepted preview, including Approximate bends, to a sibling temporary file and publishes by move without replacement. Session cancellation releases editor state. Neither operation invokes a host callback or implements the final Apply protocol below.

## 4. Native interaction protocol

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

### Adaptive anti-aliasing · M5b.3

The window includes its anti-alias preference in the inspection request key. Changing it refreshes both the selected crop and the bicubic comparison. Each export captures the setting at launch. The engine derives the filter from the same triangle map for crops and full frames, reading the immutable source directly. No additional full-frame buffer, session field or history entry is needed.

### Interpolation comparison · M5b.2

The window owns the selected method, initially Catmull–Rom. Include it in the inspection request key and capture it when starting a full-resolution export. A nondefault inspection of a deformed photo also renders a Catmull–Rom crop from the same original. Hold-to-compare switches frozen bitmaps. The extra bitmap costs about 6 MiB of packed RGB8 for a 1920 × 1080 crop before WPF storage overhead. No comparison bitmap enters export, history or session replay. Version 1 archives and their bilinear hashes remain unchanged.

### Full-resolution inspection · M5b.1

At one physical screen pixel per image pixel or above, [Inspection](../managed/Desktop/Inspection.cs) clips the inverse viewport to the photograph and rounds out to integer pixel boundaries. At actual size the viewport origin snaps to device pixels. A separate serial preview queue waits 90 ms for movement to settle. A new photo, mapping or visible rectangle supersedes earlier work. The dispatcher publishes only the current revision. A pair of frozen original and corrected bitmaps makes comparison immediate. The surface draws overlays separately.

Decode one full RGB8 source on demand from the immutable snapshot and reuse it across pans and edits. Discard it below the threshold, on file operations, session changes and close. The worker renders only the visible destination with the same global triangle order, half-integer centers, boundary handling and selected kernel as export. It samples across crop boundaries from the complete source. A failed refinement retains the interactive preview. Inspection never edits geometry, changes session hashes or supplies pixels to export.

### Standalone full-resolution export · M5a

[FullExport](../managed/Desktop/FullExport.cs) captures a settled session and uses the editor's cancellable background work gate. The desktop adapter decodes the immutable encoded snapshot at original dimensions, validates format and owns file I/O. Editing exposes read-only final validation. Engine owns [tile sampling](algorithms.md#standalone-final-rgb8-sampling--m5a) and has no WPF or host dependency. Version 1 session replay and the preview hash are unchanged.

Reserve an estimated six packed RGB8 buffers against the runtime memory limit less managed allocations before decoding. This heuristic cannot predict native allocations or guarantee available RAM. Source and destination are full arrays (shared for identity). Coverage is tile-local, parallel work is capped at 12 workers and verification compares 64-row strips. No dense inverse field is stored.

Create a unique sibling temporary file exclusively. Use a common RGB8 render for PNG and JPEG. Retain the embedded ICC profile and remove other ancillary tags added by the Windows PNG encoder. JPEG quality 100 is an explicit lossy conversion after rendering. Flush to disk, compare the reopened ICC profile bytes and decode every row to verify readability and dimensions (also require exact sample equality for PNG) before the final cancellation check and non-replacing move. The move is the commit point. Cancellation during a native codec call waits for it to return. Handled failures remove the temporary file where possible. A process crash can leave a temporary file. Rename guarantees depend on the filesystem. Photoshop publication is separate.

Two tightly packed 8192 × 5464 RGB16 maps require about 512 MiB combined. Track actual strides, alpha, tiles, mapped pages, solver factors and unmanaged allocations separately. Reserve space for the final render before accepting Apply. Do not allocate a full displacement image when triangle sampling suffices. Bound parallel tile work and release old factorizations before constructing very large replacements where possible.

Use the declared host sample maximum. Confirm the expected 0–32768 range with ramps. Keep native input unchanged and bypass numeric conversion wherever exact identity is required. Compare pixel values and profile metadata after a complete host round trip.

## 7. Persistence, recovery and privacy

### Standalone session files · v0.5-M4

[SessionFile](../managed/Editing/SessionFile.cs) owns version 1 of the offline `.curvewarp` ZIP format (FR-SESSION-001–007, AC-014/025). [Desktop commands](../managed/Desktop/SessionFiles.cs) own file selection, replacement confirmation and background cancellation.

- `manifest.json` records schema version, original basename, original and preview dimensions, error bound and SHA-256 checksums of the original encoded bytes, configuration, rebuilt features and RGB8 preview. Synthetic fixtures without encoded files use original raster bytes. Checksums detect discrepancies but do not authenticate the author. The basename is only a picker hint. The user must locate the original if the open photo does not match.
- `curves.json` records cubic geometry in original pixels, parameter knots, tangent modes, protection, influence, hidden IDs, selection, unbound work and display flags. A curve captured on a corrected preview depends on the inverse map at that point. The source display trace alone cannot reproduce it. Immutable geometry records rebuild each capture through the ordinary solver. Capture IDs are one-based record positions. Consecutive absolute targets for the same curve collapse into one. Undo checkpoints share the record list so branching saves the current correction.
- Earlier geometry, including deleted curves, may remain in the file while other curves exist. Removing the last feature clears the records. The file excludes photo pixels, full paths, meshes, factors, Undo/Redo stacks and viewport position. Reopening starts a fresh history. The strict reconstruction checks can reject files across changes to the solver, decoder or serialization. Cross-version migration remains open.

For NFR-SEC-009/010 the reader accepts exactly two entries in memory and extracts no paths. Limits are 4 KiB for the manifest, 8 MiB for configuration, 8 MiB plus 64 KiB for the archive, JSON depth 20, 512 geometry records, 64 simultaneous curves, 1,024 parts per stored trace and 16,384 stored parts overall. It checks finite values, coordinate bounds, continuity, knots, IDs and references. Unknown fields, duplicate keys and unsupported versions fail before reconstruction. Imported data can only describe the fixed set of geometry changes.

Save flushes a new sibling temporary file, reads it back and rebuilds the correction before moving it into place with replacement only when requested. Atomic replacement depends on the filesystem. Open constructs a separate candidate and checks the error bound and both reconstructed hashes before publishing on the dispatcher. Cancellation is cooperative between operations and inside cancellable solves. Longer capture sequences increase save and open time. Recovery checkpoints, presets, masks and explicit orientation and profile handling remain future work.

## 8. Integration acceptance

| Trial | Observable evidence required |
|---|---|
| Host discovery | CS6 lists the x64 filter and reports correct dimensions and depth |
| Round trip | Identity byte comparison, inversion, Undo and Cancel on disposable 8/16-bit documents |
| Standalone | Two constrained features and one protected curve work without Photoshop |
| IPC | Kill editor during editing and while producing output. Host remains usable with original content |
| Automation | Apply retains one corrected copy. Cancel restores layer stack, selection and active layer. Record history behavior |
| Large image | Verify 45 MP and width above 32,767, including row strides and offsets |
| Fidelity | Compare rendered tiles at seams, boundaries, transparent edges and protected regions |

The [PoC A log](poc-a.md) records CS6 discovery, metadata, exact identity, inversion, immediate Undo and pre-transfer Cancel on two flat RGB8/16 fixtures. Rollback during transfer and the remaining integration trials are pending.
