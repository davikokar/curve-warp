# Windows development setup

For a new Desktop installation or a Photoshop CS6 x64 add-in update on the configured workstation, follow [Build and install Curve Warp](../BUILD-AND-INSTALL.md).

Run from the checkout root in PowerShell on an interactive x64 desktop. All generated files below stay in ignored directories. No step installs a Photoshop plug-in or requires Photoshop to run.

Benchmarks using `trial_folder` remove their own generated images, sessions and buffers when Python exits, including after an assertion failure. To inspect those files, set `$env:CURVE_WARP_KEEP_TRIALS="1"` before running the benchmark and use `Remove-Item Env:CURVE_WARP_KEEP_TRIALS` afterward to restore automatic cleanup. A forced process termination can leave files behind.

## Prerequisites

For [M9.3.1](m931.md), use the .NET 10 tools below. M7 and earlier .NET 9 instructions describe historical builds. For versioned archives, license inventory and isolated lifecycle tests see [M9.3](m93.md). The Adobe SDK and native toolchain below apply to Photoshop development.

Use Python 3.11 x64, .NET SDK 10.0.405 with Windows Desktop 10.0.16 x64, Visual C++ 2012 x64 and Windows Kits 8.0. See [PoC A](poc-a.md) for native paths and the pinned Adobe SDK sparse checkout under `build/adobe`. Follow the [PoC B package instructions](poc-b.md) for the local CSparse archive. Keep the SDK and packages out of Git.

On a fresh checkout, create the Python environment once.

```powershell
python -m venv build/venv
build/venv/Scripts/python.exe -m pip install --only-binary=:all: -r benchmarks/requirements.txt
build/venv/Scripts/python.exe -m pip check
```

## Build and run

Set these variables in each new test shell. The example uses the [Microsoft Windows x64 SDK ZIP](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) extracted under `build/M9_3_1/sdk`. Check its SHA-512 against the [release metadata](https://dotnetcli.blob.core.windows.net/dotnet/release-metadata/10.0/releases.json). If using an installed SDK, omit the two DOTNET_ROOT assignments and the SDK entry in PATH. The first build uses the default output. The second isolates the editor used by the M6e layer filter. The source build uses the local CSparse archive. For a self-contained publish, prepare the pinned [runtime feed](m931.md) first.

```powershell
$env:DOTNET_ROOT="$PWD\build\M9_3_1\sdk"
$env:DOTNET_ROOT_X64=$env:DOTNET_ROOT
$env:PATH="$env:DOTNET_ROOT;$PWD\build\venv\Scripts;$env:PATH"
if ((dotnet --version) -ne '10.0.405') { throw 'Check the SDK path' }
$env:DOTNET_CLI_HOME="$PWD\build\cli"
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE='false'
$env:NUGET_PACKAGES="$PWD\build\packages"
$env:NUGET_HTTP_CACHE_PATH="$PWD\build\http"
if ((Get-FileHash build/csparse.4.4.1.nupkg -ErrorAction Stop).Hash -ne '826F26D6F251E2CAE794378C5E24012E19D0E34A4D6621713170C3A03DB694D5') { throw 'Unexpected CSparse archive' }
dotnet restore managed/CurveWarp.sln --source build -m:1
if ($LASTEXITCODE) { throw 'Restore failed' }
foreach ($out in 'bin/','bin/M6e/') {
    dotnet build managed/CurveWarp.sln -c Release --no-restore -m:1 -p:UseSharedCompilation=false -p:BaseOutputPath=$out
    if ($LASTEXITCODE) { throw 'Build failed' }
}
.\native\build.cmd M6e test
if ($LASTEXITCODE) { throw 'Native test failed' }
```

Launch the [standalone editor](editor.md) with `managed/Desktop/bin/Release/net10.0-windows/CurveWarp.Desktop.exe`. The [M6e test pair](m6e.md) is in `build/M6e/x64`. Keep the filter and its complete Desktop folder together. Other build targets produce different filters with the same filename.

## Regression checks

Use [AGENTS.md](../AGENTS.md) for individual engine and diagnostic commands. Generate disposable TIFFs once with `python benchmarks/pixel_exchange.py`. The bridge test uses a private pipe and opens temporary windows. Run large-image tests individually with several GiB free.

The [color suite](editor.md#icc-display--v05-m5c3--18-december-2026) defaults to the original Dell targets. To exercise different RGB matrix profiles, set the two overrides to absolute file paths or filenames in the Windows color directory. These test inputs leave monitor associations unchanged. The Windows 10 trial used the following settings.

```powershell
$env:CURVE_WARP_ICC_NATIVE='AppleRGB.icc'
$env:CURVE_WARP_ICC_DISPLAY='ColorMatchRGB.icc'
$env:CURVE_WARP_BRIDGE='M6e'
$env:CURVE_WARP_OUTPUT='M6e'
foreach ($name in 'sampling','apply','capture','bridge','editor_trial','color_management','full_resolution','rgb16','tiff16','transparency','anti_alias','large_images') {
    python "benchmarks/$name.py"
    if ($LASTEXITCODE) { throw "$name failed" }
}
python benchmarks/apply.py --layers
if ($LASTEXITCODE) { throw "Layer Apply failed" }
```

## Windows 10 baseline · 21 December 2026

Source revision `c6669cf` with local color fixture overrides. Windows 10 build 19045 x64, Core i5-6200U, 7.4 GiB usable RAM, CPU rendering, SDK 9.0.306 and Windows Desktop 9.0.10. Python 3.11.3 with the [benchmark dependencies](../benchmarks/requirements.txt). The standard, M6b.1 and M6c.1 managed Release builds each completed with zero warnings and errors.

- The engine, reference solver, solver comparison, continuous constraints, cubic binding, binding history, shape and photographic cue trials completed. The [historical deformation comparison](rigid-mls.md) reproduced 17 hard-constraint failures in 28 diagnostic runs. Eight per MLS variant missed the gate. The sampled biharmonic offset case drifted 0.01023 px between pins. Keep these diagnostic results separate from the editor tests.
- The editor passed its session, history, preview and photographic checks. Bilinear SSIM improved from 0.61740 to 0.97839 on the distorted astronaut fixture. The 54 bends yielded 25 strict and 27 Approximate results with two folds rejected. All nine ICC comparisons agreed with LittleCMS to one RGB8 level using the alternate targets above. Physical display matching remains open.
- Full-resolution RGB8 PNG export took 9.02 s at 8192 × 5464 and 11.73 s at 33000 × 2200. Timings are individual process measurements. Some tests overlapped during this run.
- RGB16 PNG and TIFF, transparency, anti-aliasing and large-image suites passed. At 8192 × 5464, RGB16 PNG took 21.01 s and peaked at 883 MiB. This exceeded the provisional 15 s reference target on this laptop. The separate large-image trial measured first cached TIFF exports after cancellation and injected failure at 7.96 s and 893 MiB for RGB16, 9.46 s and 1066 MiB for RGBA16. Both matched uncached samples and inspection crops. These are single-bend tests.
- All five simulated RGB8 capture sizes passed twice. In isolation, time to visible editor was 2.47 s at 6000 × 4000, 3.66 s at 8192 × 5464 and 2.81 s at 33000 × 1025. The 45 MP run reached 293 MiB editor peak at visibility. The same case took 7.97 s with concurrent work. This excludes real host memory and time to final ICC presentation.
- PoC A, M6b.1, M6b.2 and M6c.1 passed native simulations. Both bridge versions passed fault injection. Photographic rollback checks used disposable simulated buffers at both depths. Photoshop was neither launched nor modified. Historical CS6 exports and the old Color build were unavailable for optional comparisons.
- The eight files in the local `build/M6c1/Release` snapshot matched the tested pair. See `build/M6c1/SHA256.txt`. Local filter SHA-256 is `4976F3063940178587CA8B24C6E8D2783E4021A13390BD003B25C09992B66B04`. This is a separate rebuild from the previous machine's snapshot. See [live inspection results](m6c1.md#live-cs6-results--21-december-2026) for the subsequent deployment. Exact interrupted-output checks remain open.
