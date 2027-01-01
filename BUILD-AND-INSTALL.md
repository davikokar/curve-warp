# Curve Warp | Build and install on Windows x64

For the personal development checkout at `C:\Git\curve-warp`. This guide covers Curve Warp Desktop and Curve Warp for Photoshop CS6 64-bit. Run the numbered sections in order, skipping the product you do not need.

| Goal | Sections |
|---|---|
| Try the current source without installing | 1 |
| Install a new standalone Desktop build | 1 and 2 |
| Update Photoshop after UI, editor or engine changes | 1 and 3 |
| Recompile the native Photoshop adapter | 1 and all of 3, including the optional native build |

**The two products have separate copies of the editor.** Updating Desktop leaves Photoshop unchanged. For ordinary UI updates, build the editor once and pair its seven runtime files with the verified native filter. Keep the old working installation until the new one passes your checks.

## 1. Build the shared editor

Use **PowerShell 7 x64** in a normal, non-administrator window. Keep this window open for all sections. Run one block at a time and stop on an error. A build uses the files currently on disk, including uncommitted edits. Save your source changes first.

If PowerShell 7 is available on your PATH, open it with `pwsh -NoProfile`. On this workstation, the following command also starts the existing local copy from Windows PowerShell if needed. Skip this command if you already have PowerShell 7 open.

```powershell
& "$env:USERPROFILE\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile
```

The following commands assume the existing local .NET 10 SDK, offline NuGet feed and Python environment. For a fresh checkout see [Windows setup](docs/setup.md) and [offline runtime packs](docs/m931.md). Desktop can be built without Photoshop or the Adobe SDK.

```powershell
$ErrorActionPreference = 'Stop'
Set-Location 'C:\Git\curve-warp'
$repo = $PWD.Path
$tag = 'Local-' + (Get-Date -Format 'yyyyMMdd-HHmmss')
$work = Join-Path $repo "build\$tag"
New-Item -ItemType Directory -Path $work | Out-Null
$env:DOTNET_ROOT = "$repo\build\M9_3_1\sdk"
$env:DOTNET_ROOT_X64 = $env:DOTNET_ROOT
$env:PATH = "$env:DOTNET_ROOT;$repo\build\venv\Scripts;$env:PATH"
$env:DOTNET_CLI_HOME = "$repo\build\cli"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:NUGET_PACKAGES = "$repo\build\packages"
$env:NUGET_HTTP_CACHE_PATH = "$repo\build\http"
$env:CURVE_WARP_OUTPUT = $tag
$env:CURVE_WARP_KEEP_TRIALS = '0'
$env:PYTHONDONTWRITEBYTECODE = '1'
$python = "$repo\build\venv\Scripts\python.exe"
if ((dotnet --version) -ne '10.0.405') { throw 'Check the local SDK path.' }
dotnet restore managed/CurveWarp.sln --source build/M9_3_1/feed -m:1
if ($LASTEXITCODE) { throw 'Restore failed.' }
dotnet build managed/CurveWarp.sln -c Release --no-restore -m:1 -p:UseSharedCompilation=false "-p:BaseOutputPath=bin/$tag/"
if ($LASTEXITCODE) { throw 'Release build failed.' }
$editor = "$repo\managed\Desktop\bin\$tag\Release\net10.0-windows"
$tests = "$repo\managed\EditorTests\bin\$tag\Release\net10.0-windows"
"Build $tag is in $editor"
```

Run both checks on an interactive Windows desktop. Use only disposable images when doing manual checks.

```powershell
& $python benchmarks/editor_trial.py
if ($LASTEXITCODE) { throw 'Editor checks failed.' }
& $python benchmarks/sampling.py
if ($LASTEXITCODE) { throw 'Session and export checks failed.' }
```

For a quick preview, run `& "$editor\CurveWarp.Desktop.exe"`. Close that window before continuing. This build uses the shared runtime. The timestamp identifies your build folder, while **About** shows the version from [Directory.Build.props](managed/Directory.Build.props) and the editor build number.

Each new editor build increments a local counter in `managed\.build-number`. Keep this file when cleaning the checkout. A new checkout starts at 1. A failed compilation can leave a gap. The paired packaging command below uses the same number for the Photoshop companion, standalone app and acceptance runner. To build a new standalone package independently, omit `-CompanionDll`.

## 2. Build and install Desktop

### Create a portable package

Run the packaging script in a child PowerShell 7 process so its package paths stay isolated. It publishes the current source again, bundles the private .NET runtime, checks dependencies and creates a fresh kit. Keep the source unchanged between sections 1 and 2.

```powershell
$pwsh7 = Join-Path $PSHOME 'pwsh.exe'
& $pwsh7 -NoProfile -File "$repo\packaging\Desktop.ps1" -CompanionDll "$editor\CurveWarp.Desktop.dll"
if ($LASTEXITCODE) { throw 'Desktop packaging failed.' }
```

Copy the path after **Kit ready in** from the final line. It normally ends in `build\M9_3_1\kit-xxxxxxxx`. Supply that exact path at the prompt below. The kit includes the complete `Curve Warp Desktop` folder, its portable ZIP, and a separate `Acceptance` folder. The script's default M9.3.1 label is shared by multiple builds.

```powershell
$kit = (Resolve-Path -LiteralPath (Read-Host 'Paste the new kit folder path without quotes')).Path
& $pwsh7 -NoProfile -File "$kit\Acceptance\TestDesktop.ps1"
if ($LASTEXITCODE) { throw 'Desktop package checks failed.' }
```

Expect a verified file count and passing application checks. Record the disposable test folder printed under `%TEMP%` for cleanup.

### Install alongside the old version

Close Curve Warp Desktop. Copy the entire published folder, including licenses and runtime files, into a new per-user directory. The existing M9.3.1 installation and Start menu shortcut stay available.

```powershell
$install = Join-Path $env:LOCALAPPDATA "Programs\Curve Warp $tag"
New-Item -ItemType Directory -Path $install | Out-Null
Copy-Item -LiteralPath "$kit\Curve Warp Desktop" -Destination $install -Recurse
$app = "$install\Curve Warp Desktop"
& $pwsh7 -NoProfile -File "$kit\Acceptance\TestDesktop.ps1" -Desktop $app
if ($LASTEXITCODE) { throw 'Installed copy failed verification.' }
"Launch $app\CurveWarp.Desktop.exe"
```

1. Open the printed executable in Explorer. Open a disposable photo, draw a line, move it and try Undo. Save a session, reopen it, and export a preview and a full-resolution PNG.
2. For a Start menu entry, right-click the new executable and choose **Create shortcut**. Name it `Curve Warp Desktop` followed by your build tag. Press **Win+R**, enter `shell:programs` and move the new shortcut there.
3. To roll back, close the new editor and use the old shortcut. On this workstation the previous executable is `%LOCALAPPDATA%\Programs\Curve Warp M9.3.1\Curve Warp Desktop\CurveWarp.Desktop.exe`. Keep copies of old sessions because newer session features may require a newer editor.

## 3. Build and install the Photoshop CS6 add-in

The target is **Photoshop CS6 64-bit** with the **x64 .NET 10 Windows Desktop Runtime**. The tested version is 10.0.16. Check the shared runtime independently of the repository SDK.

```powershell
& "$env:ProgramFiles\dotnet\dotnet.exe" --list-runtimes
```

Look for `Microsoft.WindowsDesktop.App 10.0.x`. The plug-in uses a small companion editor. Keep the self-contained Desktop package from section 2 separate.

### Select the native filter

For normal editor updates, run this block and skip to **Stage the new companion**. It checks the previously qualified M9.3.3 filter against the [recorded SHA-256](docs/m933.md). The test host is used only in the workspace.

```powershell
$native = "$repo\build\M9_4\build\M6e\x64"
$baseline = "$native\CurveWarp.8bf"
$expected = 'BB3BE8F5CE69EAB9CDADAD1741445C3C3D4FD71A926D7E84970068BCC257DA41'
if ((Get-FileHash -LiteralPath $baseline).Hash -ne $expected) { throw 'Check the verified filter backup.' }
```

### Optional native build

Use this only when the native adapter or its interface changed. Run the preceding block first. You need the local Adobe plug-in SDK, Visual Studio 2022 17.14 with x64 C++ tools, Windows SDK 10.0.26100 and the M9.3.3 backup companion. See [native qualification](docs/m933.md). The script rebuilds files in `build\M9_3_3\build\M6e\x64` and `build\M9_3_3\rollback`. Preserve any needed previous outputs outside those folders first.

```powershell
.\native\modern.cmd test
if ($LASTEXITCODE) { throw 'Native compilation or tests failed.' }
$native = "$repo\build\M9_3_3\build\M6e\x64"
$dumpbin = "$env:ProgramFiles\Microsoft Visual Studio\2022\Community\VC\Tools\MSVC\14.44.35207\bin\Hostx64\x64\dumpbin.exe"
& $python benchmarks/native_filter.py $baseline "$native\CurveWarp.8bf" --dumpbin $dumpbin
if ($LASTEXITCODE) { throw 'Review native exports, resources and dependencies.' }
```

The native script tests with a backup companion. The next step pairs the selected filter with your new editor. A recompiled filter can have a different hash. Review any intended interface changes and test the matching pair before installation.

### Stage the new companion

Run this once per build. It prepares a clean installation folder and a separate simulated host. Only the folder named `Davico` goes into Photoshop.

```powershell
$plugin = "$work\Davico"
$sim = "$work\build\M6e\x64"
New-Item -ItemType Directory -Path "$plugin\Desktop",$sim | Out-Null
Copy-Item -LiteralPath "$native\CurveWarp.8bf" -Destination $plugin
$files = @(
    'CurveWarp.Desktop.exe', 'CurveWarp.Desktop.dll',
    'CurveWarp.Desktop.deps.json', 'CurveWarp.Desktop.runtimeconfig.json',
    'CurveWarp.Editing.dll', 'CurveWarp.Engine.dll', 'CSparse.dll'
)
foreach ($file in $files) {
    Copy-Item -LiteralPath "$editor\$file" -Destination "$plugin\Desktop"
}
Copy-Item -LiteralPath "$plugin\CurveWarp.8bf","$native\BridgeTest.exe" -Destination $sim
Copy-Item -LiteralPath "$plugin\Desktop" -Destination $sim -Recurse
"Photoshop installation source: $plugin"
```

### Test before copying into Photoshop

These tests exercise the staged bridge without installing it. Run them individually in the same shell. The isolated working folder keeps the existing M6e test installation untouched. Expect RGB8 and RGB16 Apply results to match Desktop.

```powershell
$env:CURVE_WARP_BRIDGE = 'M6e'
$runnerCopy = "$work\managed\EditorTests\bin\$tag\Release"
New-Item -ItemType Directory -Path $runnerCopy | Out-Null
Copy-Item -LiteralPath $tests -Destination $runnerCopy -Recurse
Push-Location $work
try {
    & $python "$repo\benchmarks\bridge.py"
    if ($LASTEXITCODE) { throw 'Bridge checks failed.' }
    & $python "$repo\benchmarks\capture.py"
    if ($LASTEXITCODE) { throw 'Capture checks failed.' }
    & $python "$repo\benchmarks\apply.py" --tests $tests
    if ($LASTEXITCODE) { throw 'Apply checks failed.' }
    & $python "$repo\benchmarks\apply.py" --tests $tests --layers
    if ($LASTEXITCODE) { throw 'Layer checks failed.' }
} finally {
    Pop-Location
}
```

### Install or update in Explorer

1. Save your work. Close **all** Photoshop and Curve Warp windows. In Explorer open `C:\Program Files\Adobe\Adobe Photoshop CS6 (64 Bit)\Plug-ins`. Administrator approval may be needed here.
2. If `Davico` exists, copy the entire folder to a dated backup **outside all Photoshop plug-in folders**. Verify the backup contains the filter and its adjacent Desktop files. Preserve any unrelated files. Keep the original [recovery kit](docs/m935.md) separately.
3. For an update, move the old `CurveWarp.8bf` and its companion `Desktop` folder out of plug-in discovery after verifying the backup. Keep unrelated plug-ins in place. Avoid merging old and new companion files.
4. Copy the staged `Davico` folder into `Plug-ins`. If `Davico` already contains unrelated files, copy only the staged filter and its complete `Desktop` subfolder into it. Keep just one discoverable copy of the filter. Check the resulting layout.

```text
Plug-ins\Davico\
    CurveWarp.8bf
    Desktop\
        CurveWarp.Desktop.exe
        CurveWarp.Desktop.dll
        CurveWarp.Desktop.deps.json
        CurveWarp.Desktop.runtimeconfig.json
        CurveWarp.Editing.dll
        CurveWarp.Engine.dll
        CSparse.dll
```

Verify all eight installed files against the staged build before launching CS6.

```powershell
$installed = "$env:ProgramFiles\Adobe\Adobe Photoshop CS6 (64 Bit)\Plug-ins\Davico"
foreach ($item in Get-ChildItem -LiteralPath $plugin -File -Recurse) {
    $relative = $item.FullName.Substring($plugin.Length + 1)
    $copy = Join-Path $installed $relative
    if ((Get-FileHash -LiteralPath $copy).Hash -ne (Get-FileHash -LiteralPath $item.FullName).Hash) {
        throw "Installed file differs: $relative"
    }
}
```

**Live check.** Restart Photoshop CS6 x64, open a disposable RGB image and choose **Filter → Curve Warp → Curve Warp…**. Confirm the new interface appears. Try **Discard and return** first. Reopen the filter, move a curve and choose **Apply**. Confirm a single Photoshop History step and use **Ctrl+Z** immediately, before saving. Repeat on a disposable 16-bit or transparent layer if you use those workflows.

**Rollback.** Close both programs. Move the new filter and companion outside plug-in discovery, then restore the complete previous pair from your backup. Restart Photoshop and repeat the live check. If the menu is missing, check the 64-bit installation path and look for duplicate filters. If the editor fails to launch, check the shared runtime and all seven companion files.

## Cleanup

The Python trials normally clean up their own temporary photos and buffers. After testing and installation, keep the kits, checksums, licenses, backups and any evidence you need. Check the exact paths before removing disposable files.

- Each `TestDesktop.ps1` run leaves its own `%TEMP%\Curve Warp acceptance <id>` folder. Remove only those created by your runs after verification.
- The new kit's `obj`, `packages`, `feed`, `cli` and `runner` folders are packaging intermediates. Keep the two ZIPs, `SHA256.txt`, `Acceptance` and `Curve Warp Desktop`.
- The simulated copies in `$work\build` and `$work\managed` and the four managed projects' `bin\<your tag>` folders are disposable once no longer in use. Keep the staged `$work\Davico` if you want to reinstall it.

Leave the shared SDK, offline feed, Python environment, Adobe SDK and recovery folders intact. These unsigned builds are for personal testing. See [recovery instructions](packaging/Personal.txt) for restoring the original 0.5 packages.
