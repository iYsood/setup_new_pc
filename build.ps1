# Builds D7M Services: icon + wizard art, single-file exe, installer.
# Usage: powershell -ExecutionPolicy Bypass -File build.ps1 [-Version 1.0.0]
param([string]$Version = "1.0.0")
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

Write-Host "Generating icon and installer artwork…"
dotnet run --project tools/IconGen -c Release -- src/D7M.Services/Assets installer
if ($LASTEXITCODE -ne 0) { throw "IconGen failed" }

Write-Host "Publishing D7MServices.exe…"
if (Test-Path publish) { Remove-Item publish -Recurse -Force }
dotnet publish src/D7M.Services -c Release -o publish -p:Version=$Version
if ($LASTEXITCODE -ne 0) { throw "Publish failed" }

$iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe") |
    Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw "Inno Setup 6 not found. Install it with: winget install JRSoftware.InnoSetup" }

Write-Host "Compiling the installer…"
New-Item -ItemType Directory -Force dist | Out-Null
& $iscc "/DAppVersion=$Version" installer\D7M.Services.iss
if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed" }
Copy-Item publish\D7MServices.exe "dist\D7M-Services-$Version-portable.exe" -Force
Get-ChildItem dist | Format-Table Name, @{n = "MB"; e = { [math]::Round($_.Length / 1MB, 1) } }
