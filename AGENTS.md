# Curve Warp | Agent instructions

Curve Warp supports two products from one codebase. Curve Warp Desktop is an independent Windows application. Curve Warp for Photoshop is the Adobe Photoshop CS6 x64 add-in. Both use the same editor and Curve Warp Engine. Write code, tests, documentation and interface text in English.

## Read by task

- [Glossary](glossary.md) for shared domain language. Add significant new concepts here.
- [Product requirements](docs/prd.md) for behavior, requirement IDs, scope, acceptance and releases.
- [Roadmap](docs/roadmap.md) for product scope, milestone order and outstanding release evidence.
- [Technology stack](docs/tech-stack.md) before changing dependencies, build settings or host integration.
- [Architecture](docs/architecture.md) before changing module boundaries, session state or IPC.
- [Algorithms](docs/algorithms.md) for geometry, solvers, validation, resampling and benchmarks.

Load additional design, testing, conventions and decision records when relevant and available. Keep this file under 300 lines. Put detailed decisions in focused documents.

## Product invariants

1. Draw and refine an unbound curve without deforming the image. Bind with no visible change. Preserve source geometry except through Edit Source.
2. Reshape or straighten the target. Solve compatible enabled constraints together. Preserve protected geometry and detect conflicts and foldovers before full-resolution export or Apply.
3. Preview and render from the immutable original. Perform a single final resampling. Preserve identity, unchanged pixels, supported depth, alpha and color profiles.
4. Preserve source files, previous exports and Photoshop documents on cancellation or failure. Keep Desktop edits available after cancelled export. Test with disposable copies only.
5. Keep the engine usable without Photoshop or WPF. Verify CS6 APIs on the target host. Treat untested architecture and performance choices as provisional.
6. Keep Desktop usable without Photoshop, its plug-ins or the Adobe SDK. Keep host callbacks and document changes in the Photoshop adapter. Share correction behavior across products.

## Development workflow

- Inspect relevant code and docs first. Keep changes scoped and independently verifiable. Preserve existing user edits.
- Make ordinary implementation decisions autonomously. Record assumptions and unresolved compatibility questions.
- Separate geometry, numerical providers, image sampling, editing state and host operations. Specify coordinates, units, tolerances, ownership and cancellation semantics.
- Prefer small testable components. Avoid speculative abstractions, unnecessary dependencies and unrelated refactoring.
- Trace behavioral changes to stable PRD IDs. Update tests and documentation together. Identify the affected products. For shared changes, test both workflows and compare matched lossless output where supported. Report Desktop, simulated-host and live CS6 evidence separately, including gaps.
- When parallel work is authorized, use independent ownership and isolated worktrees where appropriate.
- Keep secrets, SDKs, original photos, temporary buffers and private test content out of version control. Respect third-party licensing. Do not install software, modify Photoshop, discard changes, commit or push without authorization.
- After testing, automatically clean up temporary files created by your own runs, including scratch builds, generated fixtures, packaging intermediates and temporary logs. Track exact paths from creation, wait for dependent processes to finish and verify cleanup, including after failures. Never sweep existing folders. Preserve development tools and caches, user files, backups, recovery kits, release artifacts, required evidence and deliverables. Report any leftovers you could not remove.

## Commands and evidence

See [Windows setup](docs/setup.md) for a fresh checkout, isolated Python dependencies, both Release builds and optional ICC test profile overrides.

Run `python benchmarks/editor_trial.py` after the Release build for the [standalone editor](docs/editor.md), including WPF command, preview revision, geometry and photographic checks.

Run `python benchmarks/sampling.py` with the same `CURVE_WARP_OUTPUT` for [M8](docs/m8.md) workspace layout, unsaved work, cross-process session and export comparisons, malformed settings and version 1 migration. Run capture.py and apply.py with the staged M6e bridge and matching editor tests for Photoshop layout, cancellation and close checks.

Run `python benchmarks/rgb16.py` after the Release build for [RGB16 PNG](docs/editor.md) readback, numerical probes, inspection, session and large-image checks. OpenCV is a local test dependency only.

Run `python benchmarks/tiff16.py` for flattened TIFF input, native-depth cross-format output, invalid layouts and optional replay of the prior CS6 fixture. Requires the same local test environment plus tifffile.

Run `python benchmarks/transparency.py` for straight RGBA8/16 PNG and TIFF, hidden-color tests, area reduction, inspection, JPEG compositing and session replay. Run `python benchmarks/anti_alias.py` for the compressed transparent edge checks.

Run `python benchmarks/color_management.py` for standalone ICC display, monitor fallback, inspection and LittleCMS comparisons. See [editor prerequisites](docs/editor.md#icc-display--v05-m5c3--18-december-2026) for local profile files.

Run `python benchmarks/large_images.py` on Windows with several GiB of free space for 45 MP RGB16 and RGBA16 export, inspection reuse, cancellation and retry checks. The preserved Color build supplies the optional M5c.3 comparison.

Run `python benchmarks/reference_solver.py` from the root with NumPy and SciPy for the synthetic sparse reference experiment. It measures constrained solves only.

Run `native\build.cmd test` from the root on the [verified PoC A setup](docs/poc-a.md). It builds the x64 filter and tests it outside Photoshop.

Run `native\build.cmd M6b2 test` and `python benchmarks/rollback.py` on an interactive Windows desktop for the [M6b.2 diagnostic](docs/m6b2.md). Only an authorized CS6 trial can establish rollback. Use disposable fixtures exclusively.

For [M6d.4](docs/m6d4.md), substitute M6d4 in the M6d.3 commands and keep both environment variables set for the RGB8 and RGB16 trials. Use the CS6 baseline for exact rollback comparisons. Preserve the verified M6d.3 package outside plug-in discovery.

For [M6e](docs/m6e.md), use M6e for the Release output, native build and both benchmark environment variables. Run apply.py with and without --layers, bridge.py and capture.py. Keep the M6d.4 backup outside plug-in discovery. Live layer isolation and rollback need disposable CS6 documents.

For [M6d.3](docs/m6d3.md), substitute M6d3 in the M6c.2 build and test commands. Run `python benchmarks/apply.py --large` for simulated Apply versus lossless Desktop output. Run the Desktop depth, transparency, anti-alias and large-image suites with `CURVE_WARP_OUTPUT=M6d3`. Preserve the verified M6d.2 backup. Test live Apply on disposable copies only.

For [M6d.2](docs/m6d2.md), use the M6c.2 commands below with M6d2 throughout. The simulated host exercises real WPF output controls and injected faults. Live diagnostic buttons write pixels. Keep M6c.2 and M6d.1 backups outside plug-in discovery.

For [M6d.1](docs/m6d1.md), run `native\build.cmd M6d1 test` and `python benchmarks/rollback.py --build M6d1`. The diagnostic writes pixels. Keep M6c.2 backed up outside plug-in discovery. Verify the complete live export set with `python benchmarks/rollback.py --exports build/M6d1/Live/Exports`.

For [M6c.2 preview editing](docs/m6c2.md), build with `-p:BaseOutputPath=bin/M6c2/` and run `native\build.cmd M6c2 test`. Set `CURVE_WARP_BRIDGE=M6c2` for capture.py and bridge.py and `CURVE_WARP_OUTPUT=M6c2` for editor_trial.py, color_management.py and full_resolution.py. Substitute M6c1 throughout for [M6c.1 inspection](docs/m6c1.md).

For [M6b.1](docs/m6b1.md), build the solution with `-p:BaseOutputPath=bin/M6b1/`, then run `native\build.cmd M6b1 test` and `python benchmarks/bridge.py` on an interactive Windows desktop. Set `CURVE_WARP_OUTPUT=M6b1` for the isolated editor trial. These tests use a simulated host.

Follow [Windows setup](docs/setup.md) for the .NET 10 SDK and local restore. Build with `dotnet build managed/CurveWarp.sln -c Release --no-restore -m:1 -p:UseSharedCompilation=false`. Run `python benchmarks/photo_trial.py` for engine tests and image comparisons and `python benchmarks/compare_solver.py` for isolated solver trials. See [M9.3.1](docs/m931.md) for the isolated migration tests.

Run `python benchmarks/compare_deformation.py` for [matched rigid MLS and biharmonic trials](docs/rigid-mls.md). Check the recorded hard-constraint failures separately from harness success.

Run `python benchmarks/continuous_constraints.py` for [continuous polyline tests](docs/continuous-constraints.md), independent SciPy verification and sampled, strip and conforming comparisons.

Run `python benchmarks/bezier_binding.py` and `python benchmarks/binding_history.py` for [cubic constraints and binding history](docs/binding-history.md), including original and preview correspondence, six-stage equivalence, independent numerical verification and single-pass RGB8 checks.

Run `python benchmarks/shape_preservation.py` for [off-curve shape and deterministic refinement](docs/shape-preservation.md). Compare the smooth, narrow and skewed distortions together. They agree at every supplied trace.

Run `python benchmarks/photographic_cues.py` for [alternative shape models and photographic cues](docs/photographic-cues.md). Keep clean references out of cue extraction and include naturally curved features when testing straightness assumptions.

Use synthetic patterns, realistic photographs and adverse geometry. Test identity, correspondence, simultaneous constraints, interpolation, boundaries, cancellation and repeated editing. Record environment, accuracy and memory alongside timings. Do not claim a host test based on an independent numerical experiment.
