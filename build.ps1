# Builds D7M Services: icon + wizard art, single-file exe, installer, an ARM64 portable exe, and the Linux builds (x64 and ARM64).
# Usage: powershell -ExecutionPolicy Bypass -File build.ps1 [-Version 1.0.0] [-LinuxOnly] [-NoLinux] [-SkipTests]
param([string]$Version = "1.0.0", [switch]$LinuxOnly, [switch]$NoLinux, [switch]$SkipTests)
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

if (-not $SkipTests) {
    Write-Host "Running the unit tests…"
    dotnet test --solution D7M.slnx -c Release
    if ($LASTEXITCODE -ne 0) { throw "Unit tests failed, so nothing was published" }
}

function Build-Linux([string]$Rid) {
    Write-Host "Publishing the Linux build ($Rid)…"
    $lx = "publish\$Version-$Rid"
    if (Test-Path $lx) { Remove-Item $lx -Recurse -Force }
    dotnet publish src/D7M.Services.Linux -c Release -r $Rid -o $lx -p:Version=$Version
    if ($LASTEXITCODE -ne 0) { throw "Linux publish ($Rid) failed" }
    $name = "d7m-services-$Version-$Rid"
    $stage = "publish\$name"
    if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
    New-Item -ItemType Directory -Force $stage, dist | Out-Null
    Copy-Item "$lx\d7m-services", installer\linux\install.sh, installer\linux\d7m-services.desktop $stage
    Copy-Item src\D7M.Services\Assets\d7m-256.png "$stage\d7m-services.png"
    # Windows' own tar stores files as 666; Git for Windows' GNU tar can set the executable bit Linux needs.
    $git = (Get-Command git -ErrorAction SilentlyContinue).Source
    $gnuTar = $null
    for ($d = if ($git) { Split-Path $git } else { $null }; $d -and -not $gnuTar; $d = Split-Path $d) {
        if (Test-Path (Join-Path $d "usr\bin\tar.exe")) { $gnuTar = Join-Path $d "usr\bin\tar.exe" }
    }
    if (-not $gnuTar -or -not (Test-Path $gnuTar)) { throw "GNU tar from Git for Windows not found (needed to keep the Linux binary executable)" }
    # tar -z runs gzip from the same folder, which isn't on PATH outside Git Bash.
    $oldPath = $env:PATH
    $env:PATH = (Split-Path $gnuTar) + ";" + $env:PATH
    try { & $gnuTar -czf "dist/$name.tar.gz" -C publish --owner=0 --group=0 --mode="a+rx,u+w" "$name" }
    finally { $env:PATH = $oldPath }
    if ($LASTEXITCODE -ne 0) { throw "tar failed" }
}
if ($LinuxOnly) { Build-Linux linux-x64; Build-Linux linux-arm64; Get-ChildItem dist | Format-Table Name, @{n = "MB"; e = { [math]::Round($_.Length / 1MB, 1) } }; return }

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

Write-Host "Publishing the ARM64 portable exe…"
$arm = "publish\$Version-arm64"
if (Test-Path $arm) { Remove-Item $arm -Recurse -Force }
dotnet publish src/D7M.Services -c Release -r win-arm64 -o $arm -p:Version=$Version
if ($LASTEXITCODE -ne 0) { throw "ARM64 publish failed" }
Copy-Item "$arm\D7MServices.exe" "dist\D7M-Services-$Version-arm64-portable.exe" -Force

if (-not $NoLinux) { Build-Linux linux-x64; Build-Linux linux-arm64 }
Get-ChildItem dist | Format-Table Name, @{n = "MB"; e = { [math]::Round($_.Length / 1MB, 1) } }
