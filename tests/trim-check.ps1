# Checks that trimming didn't break anything: publishes D7M trimmed and untrimmed, runs the read-only self-test
# (--selftest) with each, and compares what they found. Both runs must report the same sections
# and the same errors, apart from network errors. Runs without the admin prompt, so admin-only checks fail the same way in both.
# Usage: powershell -ExecutionPolicy Bypass -File tests/trim-check.ps1
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot
$work = Join-Path ([IO.Path]::GetTempPath()) "d7m-trim-check"
if (Test-Path $work) { Remove-Item $work -Recurse -Force }

# Network failures (GitHub's rate limit, timeouts) differ from run to run and have nothing to do with trimming.
$netError = 'status code|rate limit|timed out|timeout|No such host|didn''t answer|SSL|connection'
$script:netSkipped = @()

function Get-Shape($node, $path) {
    # Every property path in the report, with arrays folded, so values that change between runs (speeds, sizes) don't matter.
    if ($node -is [System.Management.Automation.PSCustomObject]) {
        foreach ($p in $node.PSObject.Properties) {
            if ($p.Name -like "*Error*" -and "$($p.Value)" -match $netError) { $script:netSkipped += "$path.$($p.Name): $($p.Value)"; continue }
            $path + "." + $p.Name; Get-Shape $p.Value ($path + "." + $p.Name)
        }
    } elseif ($node -is [System.Collections.IEnumerable] -and $node -isnot [string]) {
        foreach ($i in $node) { Get-Shape $i ($path + "[]") }
    }
}

$results = @{}
foreach ($trim in "true", "false") {
    $out = Join-Path $work "trim-$trim"
    dotnet publish "$root/src/D7M.Services" -c Release -o $out -p:PublishTrimmed=$trim -p:D7MAsInvoker=true | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "publish (trimmed=$trim) failed" }
    $exe = Get-Item "$out/D7MServices.exe"
    # Both runs must be without admin, or admin-only checks (TPM, service uptime) answer in one and not the other.
    if (-not ([Text.Encoding]::UTF8.GetString([IO.File]::ReadAllBytes($exe.FullName)) -match 'level="asInvoker"')) { throw "$exe would ask for admin" }
    $report = Join-Path $work "selftest-$trim.json"
    $p = Start-Process $exe.FullName -ArgumentList "--selftest", $report -Wait -PassThru
    $json = Get-Content $report -Raw | ConvertFrom-Json
    $results[$trim] = @{
        Code = $p.ExitCode; MB = [math]::Round($exe.Length / 1MB, 1)
        Shape = @(Get-Shape $json "" | Sort-Object -Unique)
        Errors = @($json.PSObject.Properties | Where-Object { $_.Name -like "*Error*" -and $_.Value -and "$($_.Value)" -notmatch $netError } | ForEach-Object { "$($_.Name): $($_.Value)" } | Sort-Object)
    }
    Write-Host ("trimmed={0}: {1} MB, self-test failures {2}, {3} report fields" -f $trim, $results[$trim].MB, $p.ExitCode, $results[$trim].Shape.Count)
}

$t, $u = $results["true"], $results["false"]
$diff = @(Compare-Object $u.Shape $t.Shape | ForEach-Object { "$($_.SideIndicator) $($_.InputObject)" })
$errDiff = @(Compare-Object $u.Errors $t.Errors | ForEach-Object { "$($_.SideIndicator) $($_.InputObject)" })
if ($script:netSkipped.Count) {
    Write-Host "Ignored network errors (not caused by trimming):" -ForegroundColor Yellow
    $script:netSkipped | Sort-Object -Unique | ForEach-Object { Write-Host "  $_" }
}
if ($diff.Count -or $errDiff.Count) {
    Write-Host "Trimmed build differs (=> only trimmed, <= only untrimmed):" -ForegroundColor Red
    $diff + $errDiff | ForEach-Object { Write-Host "  $_" }
    exit 1
}
Write-Host "Same report trimmed and untrimmed." -ForegroundColor Green
if ($u.Errors.Count) { Write-Host "Errors in both (expected without admin):"; $u.Errors | ForEach-Object { Write-Host "  $_" } }
