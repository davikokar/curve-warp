# Extract both ZIPs side by side. No development tools or network required.
param([string]$Desktop=(Join-Path (Split-Path $PSScriptRoot) 'Curve Warp Desktop'))
$ErrorActionPreference='Stop'
$Desktop=(Resolve-Path -LiteralPath $Desktop).Path
$manifest=Get-Content -LiteralPath "$PSScriptRoot/Desktop.sha256"
$files=@(Get-ChildItem -LiteralPath $Desktop -Recurse -File -Force)
if ($manifest.Count -ne $files.Count) {throw 'Unexpected package file count'}
foreach ($line in $manifest) {
    $hash,$name=$line -split '  ',2
    if ((Get-FileHash -LiteralPath (Join-Path $Desktop $name)).Hash -ne $hash) {throw "Mismatch in $name"}
}
"Verified $($files.Count) Desktop files"
$work=Join-Path $env:TEMP ('Curve Warp acceptance '+[guid]::NewGuid().ToString('N'))
$bin=Join-Path $work 'Runtime'
New-Item -ItemType Directory -Path $work | Out-Null
Copy-Item -LiteralPath $Desktop -Destination $bin -Recurse
foreach ($ext in 'exe','dll','deps.json','runtimeconfig.json') {
    Copy-Item -LiteralPath "$PSScriptRoot/CurveWarp.EditorTests.$ext" -Destination $bin
}
$before=$env:PATH
$root=$env:DOTNET_ROOT
Push-Location $work
try {
    $env:PATH="$env:SystemRoot\System32;$env:SystemRoot"
    $env:DOTNET_ROOT="$work\no-global-runtime"
    & "$bin/CurveWarp.EditorTests.exe" --desktop-package "$work/Trial"
    if ($LASTEXITCODE) {throw "Desktop acceptance failed in $work"}
    "Disposable evidence in $work/Trial"
} finally {
    $env:PATH=$before
    $env:DOTNET_ROOT=$root
    Pop-Location
}
