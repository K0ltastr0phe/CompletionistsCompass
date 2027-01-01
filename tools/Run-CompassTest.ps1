param(
    [Parameter(Mandatory = $true)][string]$InstallPath,
    [Parameter(Mandatory = $true)][string]$PlanFile,
    [string]$SaveFile = "",
    [Parameter(Mandatory = $true)][string]$ResultsDir,
    [int]$MonitorX = -1080,
    [int]$MonitorY = -480,
    [int]$TimeoutSeconds = 240,
    [switch]$KeepTestSave,
    [ValidateSet("main", "portrait")][string]$WindowMode = "portrait"
)

$ErrorActionPreference = "Stop"

if (Get-Process -Name "hollow_knight" -ErrorAction SilentlyContinue) {
    throw "hollow_knight.exe is already running. Close it before starting a test."
}

$exe = Join-Path $InstallPath "hollow_knight.exe"
if (-not (Test-Path $exe)) { throw "hollow_knight.exe was not found in $InstallPath" }
if (-not (Test-Path $PlanFile)) { throw "Plan file was not found: $PlanFile" }

$saveRoot = Join-Path $env:USERPROFILE "AppData\LocalLow\Team Cherry\Hollow Knight"
if (-not (Test-Path $saveRoot)) { throw "Save folder was not found: $saveRoot" }

$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$backup = Join-Path $env:TEMP "hk-compass-backup-$stamp.zip"
Compress-Archive -Path (Join-Path $saveRoot "*") -DestinationPath $backup -Force
Write-Host "Backed up saves to $backup"

New-Item -ItemType Directory -Force -Path $ResultsDir | Out-Null
$keptSave = Join-Path $ResultsDir "user4.dat"
$planPreview = Get-Content -Raw $PlanFile | ConvertFrom-Json
$startsNew = $false
if ($planPreview.steps) {
    $first = @($planPreview.steps)[0]
    if ($first.action -eq "newGame") { $startsNew = $true }
}

if ($KeepTestSave -and (Test-Path $keptSave) -and -not $startsNew) {
    Copy-Item -Force $keptSave (Join-Path $saveRoot "user4.dat")
    Get-ChildItem $ResultsDir -File | Where-Object { $_.Name -like "user4*" -and $_.Name -ne "user4.dat" } | ForEach-Object {
        Copy-Item -Force $_.FullName (Join-Path $saveRoot $_.Name)
    }
    Write-Host "Restored the kept slot 4 save from $ResultsDir"
} elseif ($SaveFile -and (Test-Path $SaveFile)) {
    Copy-Item -Force $SaveFile (Join-Path $saveRoot "user4.dat")
} elseif ($startsNew) {
    Get-ChildItem $saveRoot -File | Where-Object { $_.Name -like "user4*" } | Remove-Item -Force
    Write-Host "Cleared slot 4 for a new game."
} else {
    throw "Save file was not found: $SaveFile"
}

$plan = $planPreview
$plan.resultsDir = $ResultsDir
if ($plan.timeoutSeconds -and [int]$plan.timeoutSeconds -gt $TimeoutSeconds) {
    $TimeoutSeconds = [int]$plan.timeoutSeconds
}
$planPath = Join-Path $ResultsDir "CompassTest.plan.json"
$plan | ConvertTo-Json -Depth 8 | Set-Content -Encoding UTF8 $planPath

$dllDir = Join-Path $InstallPath "hollow_knight_Data\Managed\Mods\CompletionistsCompass"
if (-not (Test-Path $dllDir)) {
    $dllDir = Join-Path $InstallPath "Mods\CompletionistsCompass"
}
Copy-Item -Force $planPath (Join-Path $dllDir "CompassTest.json")

$steamAppId = Join-Path $InstallPath "steam_appid.txt"
Set-Content -Path $steamAppId -Value "367520" -NoNewline
$env:SteamAppId = "367520"
$env:SteamGameId = "367520"

$windowWidth = 960
$windowHeight = 540
if ($WindowMode -eq "main") {
    $windowWidth = 1280
    $windowHeight = 720
    Add-Type -AssemblyName System.Windows.Forms
    $screen = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $MonitorX = [int]($screen.X + (($screen.Width - $windowWidth) / 2))
    $MonitorY = [int]($screen.Y + (($screen.Height - $windowHeight) / 2))
}

$args = @(
    "-screen-fullscreen", "0",
    "-screen-width", "$windowWidth",
    "-screen-height", "$windowHeight",
    "-ccTest", $planPath
)
$proc = Start-Process -FilePath $exe -ArgumentList $args -PassThru
Write-Host "Started hollow_knight.exe pid $($proc.Id)"

Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class CompassWin {
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
"@

$deadline = (Get-Date).AddSeconds($TimeoutSeconds)
$placed = $false
while (-not $proc.HasExited -and (Get-Date) -lt $deadline) {
    Start-Sleep -Milliseconds 500
    $proc.Refresh()
    if (-not $placed -and $proc.MainWindowHandle -ne [IntPtr]::Zero) {
        [CompassWin]::SetWindowPos($proc.MainWindowHandle, [IntPtr]::Zero, $MonitorX, $MonitorY, $windowWidth, $windowHeight, 0x0040) | Out-Null
        $placed = $true
        Write-Host "Moved window to $MonitorX,$MonitorY ($WindowMode ${windowWidth}x${windowHeight})"
    }
}

if (-not $proc.HasExited) {
    Write-Host "Timeout. Stopping the test game."
    Stop-Process -Id $proc.Id -Force
    $proc.WaitForExit()
}

if ($KeepTestSave) {
    Get-ChildItem $saveRoot -File | Where-Object { $_.Name -like "user4*" } | ForEach-Object {
        Copy-Item -Force $_.FullName (Join-Path $ResultsDir $_.Name)
    }
    Write-Host "Kept slot 4 save files in $ResultsDir"
}

$restore = Join-Path $env:TEMP "hk-compass-restore-$stamp"
New-Item -ItemType Directory -Force -Path $restore | Out-Null
Expand-Archive -Force $backup $restore
Get-ChildItem $restore -File | Where-Object {
    $_.Name -like "*.GlobalSettings.json" -or $_.Name -match "^user[1-3]"
} | ForEach-Object {
    Copy-Item -Force $_.FullName (Join-Path $saveRoot $_.Name)
}
Write-Host "Restored GlobalSettings and user1-user3 from the backup."

$results = Join-Path $ResultsDir "results.json"
if (Test-Path $results) {
    $json = Get-Content -Raw $results | ConvertFrom-Json
    Write-Host ("Summary: ok={0} records={1}" -f $json.ok, @($json.records).Count)
} else {
    Write-Host "Summary: results.json was not written."
}
Write-Host "Backup kept at $backup"
