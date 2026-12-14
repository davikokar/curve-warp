# Curve Warp | Agent instructions

Project `photoshop-cs6-addin` provides interactive curve-based photographic correction for Adobe Photoshop CS6 x64. Write code, tests, documentation and interface text in English.

## Read by task

- [Glossary](glossary.md) for shared domain language. Add significant new concepts here.
- [Product requirements](docs/prd.md) for behavior, requirement IDs, scope, acceptance and releases.
- [Technology stack](docs/tech-stack.md) before changing dependencies, build settings or host integration.
- [Architecture](docs/architecture.md) before changing module boundaries, session state or IPC.
- [Algorithms](docs/algorithms.md) for geometry, solvers, validation, resampling and benchmarks.

Load additional design, testing, conventions and decision records when relevant and available. Keep this file under 300 lines. Put detailed decisions in focused documents.

## Product invariants

1. Draw and refine an unbound curve without deforming the image. Bind with no visible change. Preserve source geometry except through Edit Source.
2. Reshape or straighten the target. Solve compatible enabled constraints together. Preserve protected geometry and detect conflicts and foldovers before Apply.
3. Preview and render from the immutable original. Perform a single final resampling. Preserve identity, unchanged pixels, supported depth, alpha and color profiles.
4. Cancel and failures must leave Photoshop content intact. Test with disposable copies only.
5. Keep the engine usable without Photoshop or WPF. Verify CS6 APIs on the target host. Treat untested architecture and performance choices as provisional.

## Development workflow

- Inspect relevant code and docs first. Keep changes scoped and independently verifiable. Preserve existing user edits.
- Make ordinary implementation decisions autonomously. Record assumptions and unresolved compatibility questions.
- Separate geometry, numerical providers, image sampling, editing state and host operations. Specify coordinates, units, tolerances, ownership and cancellation semantics.
- Prefer small testable components. Avoid speculative abstractions, unnecessary dependencies and unrelated refactoring.
- Trace behavioral changes to stable PRD IDs. Update tests and documentation together. Report verification and limitations.
- When parallel work is authorized, use independent ownership and isolated worktrees where appropriate.
- Keep secrets, SDKs, original photos, temporary buffers and private test content out of version control. Respect third-party licensing. Do not install software, modify Photoshop, discard changes, commit or push without authorization.

## Commands and evidence

Run `python benchmarks/editor_trial.py` after the Release build for the [standalone editor](docs/editor.md), including WPF command, preview revision, geometry and photographic checks.

Run `python benchmarks/reference_solver.py` from the root with NumPy and SciPy for the synthetic sparse reference experiment. It measures constrained solves only.

Run `native\build.cmd test` from the root on the [verified PoC A setup](docs/poc-a.md). It builds the x64 filter and tests it outside Photoshop.

Follow [PoC B setup](docs/poc-b.md) for the local restore. Build with `dotnet build managed/CurveWarp.sln -c Release --no-restore -m:1 -p:UseSharedCompilation=false`. Run `python benchmarks/photo_trial.py` for engine tests and image comparisons and `python benchmarks/compare_solver.py` for isolated solver trials. SDK 9 is provisional.

Run `python benchmarks/compare_deformation.py` for [matched rigid MLS and biharmonic trials](docs/rigid-mls.md). Check the recorded hard-constraint failures separately from harness success.

Run `python benchmarks/continuous_constraints.py` for [continuous polyline tests](docs/continuous-constraints.md), independent SciPy verification and sampled, strip and conforming comparisons.

Run `python benchmarks/bezier_binding.py` and `python benchmarks/binding_history.py` for [cubic constraints and binding history](docs/binding-history.md), including original and preview correspondence, six-stage equivalence, independent numerical verification and single-pass RGB8 checks.

Run `python benchmarks/shape_preservation.py` for [off-curve shape and deterministic refinement](docs/shape-preservation.md). Compare the smooth, narrow and skewed distortions together. They agree at every supplied trace.

Run `python benchmarks/photographic_cues.py` for [alternative shape models and photographic cues](docs/photographic-cues.md). Keep clean references out of cue extraction and include naturally curved features when testing straightness assumptions.

Use synthetic patterns, realistic photographs and adverse geometry. Test identity, correspondence, simultaneous constraints, interpolation, boundaries, cancellation and repeated editing. Record environment, accuracy and memory alongside timings. Do not claim a host test based on an independent numerical experiment.
