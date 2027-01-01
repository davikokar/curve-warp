# Build an internal offline acceptance kit. Run from a fresh PowerShell process.
param(
    [ValidatePattern('^M[0-9]+(?:[.][0-9]+)*$')][string]$Version='M9.3.1',
    [string]$CompanionDll,
    [string]$Feed='build/M9_3_1/feed',
    [string]$Lgpl="$env:ProgramFiles\Git\mingw64\share\licenses\xz\COPYING.LGPLv2.1"
)
$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot)
if ((dotnet --version) -ne '10.0.405') { throw 'Use SDK 10.0.405.' }
$packages=@{
    # SDK restore also resolves ASP.NET. No web runtime is deployed.
    'microsoft.aspnetcore.app.runtime.win-x64.10.0.16.nupkg'='063A62B6B69C8C7BCBAF06CB3FDD3679A804724D00745C57DC624637EE88D97C'
    'csparse.4.4.1.nupkg'='826F26D6F251E2CAE794378C5E24012E19D0E34A4D6621713170C3A03DB694D5'
    'microsoft.netcore.app.runtime.win-x64.10.0.16.nupkg'='E5ECD16B22CC7E7268A7974845E343F893749E17D60A0C5AF3913401C534BCFC'
    'microsoft.windowsdesktop.app.runtime.win-x64.10.0.16.nupkg'='78F2004AA778CD044CDCB0250B4D389FF12C5263EB3BE856DD2DB9991BD4ECB2'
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
$flags=@('-r','win-x64','-m:1','--artifacts-path',"$out/obj",'-p:RuntimeFrameworkVersion=10.0.16',
    '-p:SelfContained=true','-p:UseSharedCompilation=false','-p:DebugType=None')
$flags += "-p:Version=0.5.0-$Version"
dotnet restore managed/EditorTests --source "$out/feed" @flags
if ($LASTEXITCODE) {throw 'Offline restore failed'}
function Get-EditorBuildNumber([string]$path) {
    $product=[Diagnostics.FileVersionInfo]::GetVersionInfo((Resolve-Path -LiteralPath $path).Path).ProductVersion
    if ($product -notmatch ('^'+[regex]::Escape("0.5.0-$Version")+'\+build\.(\d+)(?:\.|$)')) {
        throw "Expected a numbered 0.5.0-$Version editor, found $product"
    }
    return $Matches[1]
}
# The companion, portable package and its acceptance runner are variants of one editor build.
$number=if ($CompanionDll) {Get-EditorBuildNumber $CompanionDll}
foreach ($target in 'Desktop','EditorTests') {
    $dir=if ($target -eq 'Desktop') {$app} else {"$out/runner"}
    $stamp=@()
    if ($number) { $stamp+="-p:CurveWarpBuildNumber=$number" }
    dotnet publish "managed/$target/CurveWarp.$target.csproj" -c Release --no-restore -o $dir @flags @stamp
    if ($LASTEXITCODE) {throw "Publish failed for $target"}
    $published=Get-EditorBuildNumber "$dir/CurveWarp.Desktop.dll"
    if ($number -and $number -ne $published) {throw "Unexpected build number for $target"}
    $number=$published
}
foreach ($dll in 'CurveWarp.Engine','CurveWarp.Editing','CurveWarp.Desktop','CSparse') {
    if ((Get-FileHash "$app/$dll.dll").Hash -ne (Get-FileHash "$out/runner/$dll.dll").Hash) {
        throw "Runner mismatch for $dll"
    }
}
Copy-Item "$out/runner/CurveWarp.EditorTests.*" $checks
Copy-Item "$PSScriptRoot/TestDesktop.ps1" $checks
(Get-Content "$PSScriptRoot/Desktop.txt" -Raw).Replace('| VERSION |',"| $Version |") |
    Set-Content "$app/README.txt" -Encoding utf8NoBOM -NoNewline
$licenses=New-Item -ItemType Directory "$app/Licenses"
Copy-Item $Lgpl "$licenses/LGPL-2.1.txt"
$core="$env:NUGET_PACKAGES/microsoft.netcore.app.runtime.win-x64/10.0.16"
Copy-Item "$core/LICENSE.TXT" "$licenses/DotNet.txt"
Copy-Item "$core/THIRD-PARTY-NOTICES.TXT" $licenses
Copy-Item "$env:NUGET_PACKAGES/microsoft.windowsdesktop.app.runtime.win-x64/10.0.16/LICENSE" "$licenses/WindowsDesktop.txt"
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
