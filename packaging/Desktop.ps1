# Build an internal offline acceptance kit. Run from a fresh PowerShell process.
param(
    [ValidatePattern('^M[0-9]+(?:[.][0-9]+)*$')][string]$Version='M7',
    [string]$Feed='build/M7/feed',
    [string]$Lgpl="$env:ProgramFiles\Git\mingw64\share\licenses\xz\COPYING.LGPLv2.1"
)
$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot)
if ((dotnet --version) -ne '9.0.306') { throw 'Use the M7 SDK 9.0.306.' }
$packages=@{
    # SDK restore also resolves ASP.NET. No web runtime is deployed.
    'microsoft.aspnetcore.app.runtime.win-x64.9.0.10.nupkg'='6EC6854612AFE099F743B2C5F9A22A39BA72C23C89FE1069EE27DBEDA3544C1F'
    'csparse.4.4.1.nupkg'='826F26D6F251E2CAE794378C5E24012E19D0E34A4D6621713170C3A03DB694D5'
    'microsoft.netcore.app.runtime.win-x64.9.0.10.nupkg'='35EAA2A0F67C8D9B91F2DD945943DA8197457971AA7F4180E3AB033B0BA6907C'
    'microsoft.windowsdesktop.app.runtime.win-x64.9.0.10.nupkg'='229FBCF8D4F5EC6C4C62459FD677AE258C3A76D5EBD2E79A92C9581ADFA1F4ED'
}
$out=Join-Path $PWD ("build/$($Version.Replace('.','_'))/kit-"+[guid]::NewGuid().ToString('N').Substring(0,8))
$app="$out/Curve Warp Desktop"
$checks="$out/Acceptance"
New-Item -ItemType Directory -Path "$out/feed",$checks -Force | Out-Null
foreach ($name in $packages.Keys) {
    Copy-Item -LiteralPath (Join-Path $Feed $name) -Destination "$out/feed"
    if ((Get-FileHash "$out/feed/$name").Hash -ne $packages[$name]) { throw "Unexpected $name" }
}
if ((Get-FileHash $Lgpl).Hash -ne 'DC626520DCD53A22F727AF3EE42C770E56C97A64FE3ADB063799D8AB032FE551') {
    throw 'Expected the pinned LGPL 2.1 license text.'
}
$env:NUGET_PACKAGES="$out/packages"
$env:DOTNET_CLI_HOME="$out/cli"
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE='false'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH='false'
$flags=@('-r','win-x64','-m:1','--artifacts-path',"$out/obj",'-p:RuntimeFrameworkVersion=9.0.10',
    '-p:SelfContained=true','-p:UseSharedCompilation=false','-p:DebugType=None')
if ($Version -ne 'M7') { $flags += "-p:Version=0.5.0-$Version" }
dotnet restore managed/EditorTests --source "$out/feed" @flags
if ($LASTEXITCODE) {throw 'Offline restore failed'}
foreach ($target in 'Desktop','EditorTests') {
    $dir=if ($target -eq 'Desktop') {$app} else {"$out/runner"}
    dotnet publish "managed/$target" -c Release --no-restore -o $dir @flags
    if ($LASTEXITCODE) {throw "Publish failed for $target"}
}
foreach ($dll in 'CurveWarp.Engine','CurveWarp.Editing','CurveWarp.Desktop','CSparse') {
    if ((Get-FileHash "$app/$dll.dll").Hash -ne (Get-FileHash "$out/runner/$dll.dll").Hash) {
        throw "Runner mismatch for $dll"
    }
}
Copy-Item "$out/runner/CurveWarp.EditorTests.*" $checks
Copy-Item "$PSScriptRoot/TestDesktop.ps1" $checks
(Get-Content "$PSScriptRoot/Desktop.txt" -Raw).Replace('| M7 |',"| $Version |") |
    Set-Content "$app/README.txt" -Encoding utf8NoBOM -NoNewline
$licenses=New-Item -ItemType Directory "$app/Licenses"
Copy-Item $Lgpl "$licenses/LGPL-2.1.txt"
$core="$env:NUGET_PACKAGES/microsoft.netcore.app.runtime.win-x64/9.0.10"
Copy-Item "$core/LICENSE.TXT" "$licenses/DotNet.txt"
Copy-Item "$core/THIRD-PARTY-NOTICES.TXT" $licenses
Copy-Item "$env:NUGET_PACKAGES/microsoft.windowsdesktop.app.runtime.win-x64/9.0.10/LICENSE" "$licenses/WindowsDesktop.txt"
if (Get-ChildItem $app -Recurse -File | Where-Object Name -Match 'EditorTests|\.8bf$|\.pdb$|^Adobe|^Microsoft\.AspNetCore') {
    throw 'Unexpected package content'
}
Get-ChildItem $app -Recurse -File | Sort-Object FullName | ForEach-Object {
    (Get-FileHash $_.FullName).Hash+'  '+$_.FullName.Substring($app.Length+1)
} | Set-Content "$checks/Desktop.sha256" -Encoding ASCII
Add-Type -AssemblyName System.IO.Compression.FileSystem
foreach ($dir in $app,$checks) {
    $zip=Join-Path $out ((Split-Path $dir -Leaf).Replace(' ','-')+"-$Version-win-x64.zip")
    [IO.Compression.ZipFile]::CreateFromDirectory($dir,$zip,[IO.Compression.CompressionLevel]::Optimal,$true)
    (Get-FileHash $zip).Hash+'  '+(Split-Path $zip -Leaf) | Add-Content "$out/SHA256.txt" -Encoding ASCII
}
Write-Output "Kit ready in $out"
