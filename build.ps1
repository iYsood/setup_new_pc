# Builds D7M Services: icon + wizard art, single-file exe, installer, and the Linux build.
# Usage: powershell -ExecutionPolicy Bypass -File build.ps1 [-Version 1.0.0] [-LinuxOnly] [-NoLinux]
param([string]$Version = "1.0.0", [switch]$LinuxOnly, [switch]$NoLinux)
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

function Build-Linux {
    Write-Host "Publishing the Linux build (linux-x64)…"
    $lx = "publish\$Version-linux"
    if (Test-Path $lx) { Remove-Item $lx -Recurse -Force }
    dotnet publish src/D7M.Services.Linux -c Release -o $lx -p:Version=$Version
    if ($LASTEXITCODE -ne 0) { throw "Linux publish failed" }
    $name = "d7m-services-$Version-linux-x64"
    $stage = "publish\$name"
    if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
    New-Item -ItemType Directory -Force $stage, dist | Out-Null
    Copy-Item "$lx\d7m-services", installer\linux\install.sh, installer\linux\d7m-services.desktop $stage
    Copy-Item src\D7M.Services\Assets\d7m-256.png "$stage\d7m-services.png"
    # tar keeps the executable bit that Windows file systems don't track.
    tar -czf "dist\$name.tar.gz" -C publish --mode=755 $name 2>$null
    if ($LASTEXITCODE -ne 0) { tar -czf "dist\$name.tar.gz" -C publish $name }
}
if ($LinuxOnly) { Build-Linux; Get-ChildItem dist | Format-Table Name, @{n = "MB"; e = { [math]::Round($_.Length / 1MB, 1) } }; return }

Write-Host "Generating icon and installer artwork…"
dotnet run --project tools/IconGen -c Release -- src/D7M.Services/Assets installer
if ($LASTEXITCODE -ne 0) { throw "IconGen failed" }

Write-Host "Publishing D7MServices.exe…"
$out = "publish\$Version"
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
dotnet publish src/D7M.Services -c Release -o $out -p:Version=$Version
if ($LASTEXITCODE -ne 0) { throw "Publish failed" }

$iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe") |
    Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw "Inno Setup 6 not found. Install it with: winget install JRSoftware.InnoSetup" }

Write-Host "Compiling the installer…"
New-Item -ItemType Directory -Force dist | Out-Null
& $iscc "/DAppVersion=$Version" installer\D7M.Services.iss
if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed" }
Copy-Item "$out\D7MServices.exe" "dist\D7M-Services-$Version-portable.exe" -Force
if (-not $NoLinux) { Build-Linux }
Get-ChildItem dist | Format-Table Name, @{n = "MB"; e = { [math]::Round($_.Length / 1MB, 1) } }
