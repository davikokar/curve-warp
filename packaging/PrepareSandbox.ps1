# Stage an offline Desktop trial without exposing the repository to the guest.
param([switch]$Run,
    [ValidatePattern('^M[0-9]+(?:[.][0-9]+)*$')][string]$Version='M9.3.1',
    [string]$PackageRoot)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$base=Join-Path $root ('build/'+$Version.Replace('.','_'))
$release=if ($PackageRoot) {(Resolve-Path -LiteralPath $PackageRoot).Path} else {Join-Path $base 'Release'}
$trial=Join-Path $base ('Sandbox/'+[guid]::NewGuid().ToString('N'))
$kit=New-Item -ItemType Directory -Path "$trial\Input" -Force
$results=New-Item -ItemType Directory -Path "$trial\Results"
foreach ($file in "Curve-Warp-Desktop-$Version-win-x64.zip","Acceptance-$Version-win-x64.zip",'SHA256.txt') {
    Copy-Item -LiteralPath "$release\$file" -Destination $kit
}
Copy-Item -LiteralPath "$PSScriptRoot\SandboxGuest.ps1" -Destination $kit
& "$kit\SandboxGuest.ps1" -Version $Version -VerifyOnly
$source=[Security.SecurityElement]::Escape($kit.FullName)
$output=[Security.SecurityElement]::Escape($results.FullName)
$config="$trial\$Version.wsb"
@"
<Configuration>
  <Networking>Disable</Networking>
  <ClipboardRedirection>Disable</ClipboardRedirection>
  <AudioInput>Disable</AudioInput>
  <VideoInput>Disable</VideoInput>
  <VGpu>Disable</VGpu>
  <MemoryInMB>3072</MemoryInMB>
  <MappedFolders>
    <MappedFolder>
      <HostFolder>$source</HostFolder>
      <SandboxFolder>C:\M7Input</SandboxFolder>
      <ReadOnly>true</ReadOnly>
    </MappedFolder>
    <MappedFolder>
      <HostFolder>$output</HostFolder>
      <SandboxFolder>C:\M7Results</SandboxFolder>
      <ReadOnly>false</ReadOnly>
    </MappedFolder>
  </MappedFolders>
  <LogonCommand>
    <Command>powershell.exe -NoProfile -WindowStyle Hidden -ExecutionPolicy RemoteSigned -File C:\M7Input\SandboxGuest.ps1 -Version $Version</Command>
  </LogonCommand>
</Configuration>
"@ | Set-Content -LiteralPath $config -Encoding UTF8
Write-Output "Prepared $config"
if (!$Run) {return}
if (!(Test-Path "$env:windir\System32\WindowsSandbox.exe") -or
    !(Get-CimInstance Win32_ComputerSystem).HypervisorPresent) {
    throw 'Windows Sandbox needs an enabled feature and a running hypervisor.'
}
if (Get-Process WindowsSandbox,WindowsSandboxClient -ErrorAction SilentlyContinue) {
    throw 'A Sandbox session is already running. Use a fresh instance.'
}
Start-Process -FilePath "$env:windir\System32\WindowsSandbox.exe" -ArgumentList ('"'+$config+'"') -WindowStyle Hidden
$deadline=[DateTime]::UtcNow.AddMinutes(8)
while (!(Test-Path "$results\complete.txt")) {
    if ([DateTime]::UtcNow -gt $deadline) {throw "No completed trial. Inspect $results"}
    Start-Sleep -Seconds 3
}
Get-Content -LiteralPath "$results\trial.log"
if ((Get-Content -LiteralPath "$results\complete.txt" -Raw).Trim() -ne 'PASS') {throw 'Sandbox trial failed'}
foreach ($name in 'grid.png','grid.curvewarp','retry.png') {
    if (!(Test-Path "$results\$name" -PathType Leaf)) {throw "Missing $name"}
}
if ((Get-FileHash "$results\grid.png").Hash -eq (Get-FileHash "$results\retry.png").Hash) {
    throw 'The trial image did not change'
}
# The guest checks decoded samples. Compare the encoded export separately
# against the independent Windows 10 M7 Desktop UI export.
$retry=(Get-FileHash "$results\retry.png").Hash
if ($retry -eq '2B7C9AC2C86B45EA48CD7287BF59DBC6FF20A2C1A4E7B748F33FCEB499F61497') {
    Write-Output 'Guest PNG matches the workstation Desktop export byte for byte.'
} else {
    Write-Warning "PNG encoding differs from the Windows 10 reference. Compare decoded samples. SHA-256 $retry"
}
Write-Output "$Version guest passed. Evidence in $results"
