<#
.SYNOPSIS
  Builds MediaX Viewer: tests, self-contained Release publish, installer and portable ZIP.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File build.ps1
  powershell -ExecutionPolicy Bypass -File build.ps1 -Version 1.0.1 -SkipTests
#>
param(
    [string]$Version = '1.1.0',
    [switch]$SkipTests,
    [switch]$SkipInstaller,
    [string]$Iscc = $env:ISCC
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$artifacts = Join-Path $root 'artifacts'
$publish = Join-Path $artifacts 'publish'
Set-Location $root

function Step($m) { Write-Host "`n==> $m" -ForegroundColor Cyan }

Step 'Cleaning artifacts'
if (Test-Path $artifacts) { Remove-Item $artifacts -Recurse -Force }
New-Item -ItemType Directory $artifacts | Out-Null

if (-not $SkipTests) {
    Step 'Running tests'
    dotnet test tests/MediaXViewer.Tests/MediaXViewer.Tests.csproj -c Release --logger "trx;LogFileName=test-results.trx" --results-directory "$artifacts/test-results"
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed' }
}

Step "Publishing Release (self-contained, win-x64) v$Version"
dotnet publish src/MediaXViewer/MediaXViewer.csproj -c Release -r win-x64 --self-contained true `
    -p:PublishReadyToRun=true -p:Version=$Version -p:FileVersion="$Version.0" -p:DebugType=none -o $publish
if ($LASTEXITCODE -ne 0) { throw 'Publish failed' }

Step 'Generating libVLC plugin cache (fast first video playback)'
$gen = Start-Process (Join-Path $publish 'MediaXViewer.exe') -ArgumentList '--generate-plugin-cache' -PassThru -Wait
if ($gen.ExitCode -ne 0) { throw 'Plugin cache generation failed' }

# Sanity checks: the bundled decoders must be present.
$required = @('MediaXViewer.exe', 'libvlc\win-x64\libvlc.dll', 'libvlc\win-x64\libvlccore.dll', 'libvlc\win-x64\plugins\plugins.dat',
              'libvlc\win-x64\plugins\codec\libavcodec_plugin.dll', 'Magick.Native-Q8-x64.dll', 'THIRD-PARTY-NOTICES.md', 'LICENSE.txt',
              'icons\FilePhoto.ico', 'icons\FileVideo.ico', 'icons\FileAudio.ico')
foreach ($r in $required) {
    if (-not (Test-Path (Join-Path $publish $r))) { throw "Missing from publish output: $r" }
}
$size = (Get-ChildItem $publish -Recurse -File | Measure-Object Length -Sum).Sum / 1MB
Write-Host ("Publish folder: {0:N0} MB" -f $size)

Step 'Creating portable ZIP'
$zip = Join-Path $artifacts "MediaXViewer-$Version-portable-win-x64.zip"
Compress-Archive -Path "$publish\*" -DestinationPath $zip -CompressionLevel Optimal

if (-not $SkipInstaller) {
    Step 'Building installer'
    if (-not $Iscc) {
        $candidates = @(
            "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
            "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
            "${env:ProgramFiles(x86)}\Inno Setup 7\ISCC.exe",
            "$env:ProgramFiles\Inno Setup 7\ISCC.exe",
            "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
            "$env:LOCALAPPDATA\Programs\Inno Setup 7\ISCC.exe",
            "$env:USERPROFILE\.tools\InnoSetup\ISCC.exe")
        $Iscc = $candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
    }
    if (-not $Iscc) { throw 'Inno Setup (ISCC.exe) not found. Install it or pass -Iscc <path>.' }
    & powershell -ExecutionPolicy Bypass -File installer/generate-associations.ps1
    & $Iscc "/DMyAppVersion=$Version" "/DSourceDir=$publish" installer/MediaXViewer.iss
    if ($LASTEXITCODE -ne 0) { throw 'Installer build failed' }
}

Step 'Checksums'
Get-ChildItem $artifacts -File | Where-Object { $_.Extension -in '.exe', '.zip' } | ForEach-Object {
    $h = (Get-FileHash $_.FullName -Algorithm SHA256).Hash
    "$h  $($_.Name)" | Tee-Object -FilePath (Join-Path $artifacts 'SHA256SUMS.txt') -Append
}
Write-Host "`nDone. Artifacts in $artifacts" -ForegroundColor Green
