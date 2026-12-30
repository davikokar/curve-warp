# Run inside a fresh Windows Sandbox. VerifyOnly checks inputs on the host.
param([switch]$VerifyOnly,
    [ValidatePattern('^M[0-9]+(?:[.][0-9]+)*$')][string]$Version='M9.3.1')
$ErrorActionPreference='Stop'
$evidence='C:\M7Results'
function Confirm-Archives {
    $lines=Get-Content -LiteralPath "$PSScriptRoot\SHA256.txt"
    if ($lines.Count -ne 2) {throw 'Expected two package hashes'}
    foreach ($file in "Curve-Warp-Desktop-$Version-win-x64.zip","Acceptance-$Version-win-x64.zip") {
        $hash=(Get-FileHash -LiteralPath "$PSScriptRoot\$file").Hash
        if ($lines -notcontains "$hash  $file") {throw "Archive mismatch for $file"}
        "$hash  $file"
    }
}
if ($VerifyOnly) {Confirm-Archives; return}
if ($env:USERNAME -ne 'WDAGUtilityAccount' -or $PSScriptRoot -ne 'C:\M7Input' -or
    !(Test-Path $evidence -PathType Container)) {throw 'Expected the M7 Windows Sandbox configuration'}
function Write-Evidence([string]$message) {
    Add-Content -LiteralPath "$evidence\trial.log" -Value $message -Encoding UTF8
}
$status='FAIL'
try {
    Write-Evidence "Windows $([Environment]::OSVersion.Version) $env:PROCESSOR_ARCHITECTURE $env:USERNAME"
    if (![Environment]::Is64BitProcess) {throw 'Expected a 64-bit guest'}
    $active=[Net.NetworkInformation.NetworkInterface]::GetAllNetworkInterfaces() |
        Where-Object { $_.OperationalStatus -eq 'Up' -and $_.NetworkInterfaceType -ne 'Loopback' }
    if ($active) {throw 'An external network interface is up'}
    foreach ($path in 'C:\Git\curve-warp','C:\Program Files\Adobe','C:\Program Files (x86)\Adobe',
             'C:\Program Files\dotnet\sdk','C:\Program Files\dotnet\shared\Microsoft.WindowsDesktop.App') {
        if (Test-Path -LiteralPath $path) {throw "Unexpected guest dependency $path"}
    }
    if (Get-Process Photoshop -ErrorAction SilentlyContinue) {throw 'Photoshop running'}
    Write-Evidence 'Offline guest, no host checkout, Adobe installation or global Desktop runtime detected.'
    Confirm-Archives | ForEach-Object {Write-Evidence $_}
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $work=Join-Path $env:LOCALAPPDATA "$Version Trial"
    New-Item -ItemType Directory -Path $work | Out-Null
    foreach ($file in "Curve-Warp-Desktop-$Version-win-x64.zip","Acceptance-$Version-win-x64.zip") {
        [IO.Compression.ZipFile]::ExtractToDirectory("$PSScriptRoot\$file",$work)
    }
    $app="$work\Curve Warp Desktop"
    $process=Start-Process -FilePath "$app\CurveWarp.Desktop.exe" -WorkingDirectory $app -PassThru
    $limit=[DateTime]::UtcNow.AddSeconds(90)
    do {
        Start-Sleep -Milliseconds 500
        $process.Refresh()
        if ($process.HasExited) {throw "Desktop exited with $($process.ExitCode)"}
        if ([DateTime]::UtcNow -gt $limit) {throw 'No standalone editor window'}
    } until ($process.MainWindowTitle -eq 'Curve Warp' -and $process.Responding)
    Write-Evidence 'Standalone window opened and responded.'
    $messages=& "$work\Acceptance\TestDesktop.ps1" -Desktop $app
    $messages | ForEach-Object {Write-Evidence $_}
    $folder=($messages | Where-Object {$_ -like 'Disposable evidence in *'}) -replace '^Disposable evidence in ',''
    if (!$folder -or !($messages -like 'PASS private runtime*')) {throw 'Incomplete acceptance output'}
    foreach ($name in 'grid.png','grid.curvewarp','retry.png') {
        Copy-Item -LiteralPath "$folder\$name" -Destination $evidence
    }
    $process.Refresh()
    if ($process.HasExited -or !$process.Responding) {throw 'Desktop stopped responding'}
    $status='PASS'
} catch {
    Write-Evidence ($_ | Out-String)
} finally {
    Set-Content -LiteralPath "$evidence\complete.txt" -Value $status -Encoding ASCII
}
