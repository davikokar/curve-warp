# Curve Warp | Technology stack

Revision 1.0 · 13 December 2026 · Proposed v0.1 baseline

Use a small native Photoshop adapter and a separate C# editor. Prove image exchange and geometric correction independently. The [PRD](prd.md) defines acceptance. The [architecture](architecture.md) specifies ownership and the [algorithm notes](algorithms.md) define the benchmark.

## Current candidate · M9.3.1

The [migration](m931.md) uses the Windows x64 .NET SDK 10.0.405, Windows Desktop 10.0.16, net10.0 for the engine, editing and trials, and net10.0-windows for WPF. CSparse 4.4.1 now resolves its net10.0 assembly. Desktop ships a private runtime. Photoshop launches a framework-dependent companion, with the native M6e adapter unchanged. The earlier readiness notes below are historical.

The [M9.3.3 candidate](m933.md) uses Visual Studio 2022 Community 17.14.19, MSVC 19.44.35219 x64 and Windows SDK 10.0.26100.0. The native build retains static CRT linkage and the existing M6e interface. Keep the historical build separate for comparisons.

## 1. Local readiness

Read-only inspection of this workstation found Photoshop CS6 (64 Bit) 13.0.1, its Plug-ins directory, Visual Studio 2022 Community with MSVC 14.44.35207, and .NET SDKs 6.0.428, 9.0.306 and 9.0.321. Python 3.11 with NumPy 1.23.5 and SciPy 1.13.0 ran the reference experiment.

The [PoC A investigation](poc-a.md) verified a native build and standalone load with Visual C++ 2012, Windows SDK 8.0 and Adobe's public SDK. VS 2022 and CMake remain proposed for the longer-term build. The Android SDK includes a working CMake version command. No .NET 10 SDK appeared in the installed SDK list. Resolve managed prerequisites before the editor trial.

## 2. Component decisions

[PoC B](poc-b.md) validated a temporary net9.0 build with SDK 9.0.321. SDK 10 remains absent on 14 December 2026. Keep the intended target below pending a separate build and benchmark.

| Responsibility | First choice | Reason and acceptance gate |
|---|---|---|
| Host | Windows 11 x64, Photoshop CS6 x64 | Test Windows 10 separately. No x86 builds. |
| Native adapter | C++ with MSVC, CMake and Adobe plugin SDK | Export the filter entry point and embed PiPL resources. A successful x64 load in CS6 is the gate. |
| Document commands | ExtendScript, native Automation plugin as fallback | Test duplicate, invoke, cancel and undo together. |
| Managed engine | C# on .NET 10 LTS, net10.0 | Keep independent of desktop and host APIs. Pin an available SDK after setup. |
| Desktop | WPF on net10.0-windows, MVVM | Use WPF for commands, panels, accessibility and settings. |
| Canvas | SkiaSharp with WPF integration | One drawing surface for image tiles and overlays. Test DPI, zoom and color appearance. |
| Geometry | Project-owned double precision types | Evaluate Béziers and triangulate a regular grid deterministically. |
| Solver | CSparse.NET via NuGet CSparse 4.4.1, sparse LU trial | Verify pivoting, factor reuse, residuals, fill and cancellation latency. |
| Rendering | C# CPU kernels, bounded parallel tiles | Verify exact bypass paths, alpha and coordinate conventions before SIMD. |
| IPC | Local named pipe and nonpersistent Windows memory maps | Serialize control messages with System.Text.Json. Keep pixels in mapped buffers. |
| Persistence | System.Text.Json and System.IO.Compression | Versioned .curvewarp archive with lossless mask data. |
| Edge tracing | Evaluate OpenCvSharp for v1.0 | Benchmark gradients, path continuity and packaging before adoption. |
| Supporting services | Microsoft.Extensions abstractions as needed | Configure dependencies and local logging at the application boundary. |
| Validation | xUnit, BenchmarkDotNet, Python reference fixture | Compare correctness separately from latency. Python is a development dependency only. |

## 3. Numerical choices

Use general sparse LU first for the indefinite equality-constrained system. The reduced free-vertex problem admits Cholesky only after verifying positive definiteness. Never assume arbitrary LDLT implementations handle indefinite systems safely.

| Candidate | Decision |
|---|---|
| [CSparse.NET](https://github.com/wo80/CSparse.NET) and [package](https://www.nuget.org/packages/CSparse/4.4.1) | Managed trial. The 4.4.1 package manifest specifies LGPL-2.1-only. Review redistribution, replacement and notices before shipping. |
| [Intel oneMKL PARDISO](https://www.intel.com/content/www/us/en/docs/onemkl/developer-reference-fortran/2025-0/onemkl-pardiso-parameters-in-tabular-form.html) | First native challenger. Benchmark real symmetric indefinite mode −2, separate analysis, factorization and solves, two right-hand sides. Check runtime redistribution. |
| [Eigen](https://libeigen.gitlab.io/eigen/docs-nightly/group__TopicSparseSystems.html) | Native fallback via narrow C ABI. Evaluate SparseLU. SimplicialLDLT expects SPD. Review MPL 2.0 coverage. |
| [Math.NET Numerics](https://github.com/mathnet/mathnet-numerics) | Optional MIT-licensed small reference calculations. Prove any large factorization remains sparse. |
| [SuiteSparse](https://github.com/DrTimothyAldenDavis/SuiteSparse) | Specialist alternative. Review exact components, build flags and licenses. |
| [CDT](https://github.com/artem-ogre/CDT) | Consider MPL 2.0 constrained triangulation after regular-grid tests. Exclude [Triangle.NET](https://github.com/wo80/Triangle.NET#license) while its commercial terms remain unclear. |

Keep numerical providers in separate adapters. Record versions, notices and transitive native components, including Skia and OpenCV codecs. No redistribution decision follows from these preliminary license checks.

## 4. Host evidence and limitations

The second PoC A build uses the same native tools and exercises tiled RGB8/16 transfer. Standalone tests passed with synthetic callbacks. The optional development-only TIFF comparator uses NumPy and tifffile 2024.5.22 from the existing Python environment. Neither library ships in the filter.

The [CS6 13.0.1 x64 trials](poc-a.md) confirmed discovery, correct metadata, exact identity, inversion matching native Invert, immediate Undo and dialog cancellation for flat RGB8 and RGB16 fixtures. The observed RGB16 ramps support the 0–32768 sample convention. Cancellation during transfer remains unverified.

[Adobe's public C++ SDK](https://github.com/AdobeDocs/photoshop-cpp-sdk) targets CC. Test the oldest required interfaces, PiPL version declarations and callbacks against CS6. Keep Adobe material out of the engine and review the [SDK agreement](https://github.com/AdobeDocs/photoshop-cpp-sdk/blob/main/LICENSE.md) before distribution.

[Adobe community guidance on layer creation](https://community.adobe.com/questions-712/second-layer-output-from-photoshop-plugin-1062433) motivates the automation wrapper. [CS6 scripting reference](https://usermanual.wiki/adobe/PhotoshopCS6JavaScriptRefen.2024600616.pdf) describes duplication and history operations. [G'MIC 8bf](https://github.com/0xC0000054/gmic-8bf) and [FtPattern](https://github.com/rechmbrs/FtPattern) are integration precedents. They do not prove this adapter works on the installed host.

Extend the [16-bit filter range](https://community.adobe.com/questions-712/16bit-photoshop-filter-1105351) checks to additional layouts and alpha. Test a dimension above 32,767 before advertising large-document support.

## 5. Decision gates

1. Build a minimal x64 filter. Test Apply, Cancel and byte-exact 8/16-bit round trips on disposable documents.
2. Run the same fixture through managed sparse LU and the [reference harness](../benchmarks/reference_solver.py). Record assembly, factorization, repeated solves, peak memory and residuals.
3. If the interactive solve exceeds 10 ms at the chosen preview resolution, compare orderings, reduced domains and PARDISO before adding GPU dependencies.
4. Exercise the editor without Photoshop, then with IPC. Simulate process failure. Require unchanged host pixels on failure.
5. Pin validated versions centrally and record deployment and license evidence before packaging.

[WPF for .NET 10](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/whats-new/net100) · [SkiaSharp](https://github.com/mono/SkiaSharp) · [OpenCvSharp](https://github.com/shimat/opencvsharp) · [Memory-mapped files](https://learn.microsoft.com/en-us/dotnet/standard/io/memory-mapped-files)
