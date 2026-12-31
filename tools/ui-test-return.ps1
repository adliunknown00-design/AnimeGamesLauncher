# GUI test for the "come back after the launcher closes" feature, using a DUMMY Neverness To Everness
# folder registered through settings.ini. The dummy launcher behaves like a real bootstrap launcher:
# it starts a helper process (NTEHelper.exe) that outlives it, then exits. Anime Games Launcher must
# stay minimized until the helper has also closed, and only then restore itself.
param(
    [string]$Exe = (Join-Path $PSScriptRoot "..\tests\ui-build\AnimeGamesLauncher.exe")
)
. (Join-Path $PSScriptRoot "ui-lib.ps1")

$script:pass = 0
$script:fail = 0
function Check([bool]$cond, [string]$label) {
    if ($cond) { $script:pass++; Write-Host "PASS  $label" }
    else { $script:fail++; Write-Host "FAIL  $label" }
}

$csc = "C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe"
$id = [Guid]::NewGuid().ToString("N").Substring(0, 8)
$root = "E:\AGLTest_return_$id"
$nte = Join-Path $root "Neverness To Everness"
$launcherExe = Join-Path $nte "NTEGlobalLauncher.exe"
$helperExe = Join-Path $nte "NTEHelper.exe"
$gameExe = Join-Path $nte "Client\WindowsNoEditor\HT\Binaries\Win64\HTGame.exe"
$launcherStarted = Join-Path $nte "launcher-started.txt"
$launcherClosed = Join-Path $nte "launcher-closed.txt"
$helperClosed = Join-Path $nte "helper-closed.txt"
$gamePlayed = Join-Path (Split-Path -Parent $gameExe) "played-game.txt"
$settingsDir = Join-Path $env:APPDATA "AnimeGamesLauncher"
$settingsFile = Join-Path $settingsDir "settings.ini"
$settingsBackup = $null
$app = $null

$helperSource = @'
using System;
using System.IO;
using System.Threading;
class P {
    static void Main() {
        string dir = AppDomain.CurrentDomain.BaseDirectory;
        Thread.Sleep(12000);
        File.WriteAllText(Path.Combine(dir, "helper-closed.txt"), DateTime.Now.ToString("o"));
    }
}
'@

$launcherSource = @'
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
class P {
    static void Main() {
        string dir = AppDomain.CurrentDomain.BaseDirectory;
        ProcessStartInfo psi = new ProcessStartInfo(Path.Combine(dir, "NTEHelper.exe"));
        psi.UseShellExecute = false;
        psi.WorkingDirectory = dir;
        Process.Start(psi);
        File.WriteAllText(Path.Combine(dir, "launcher-started.txt"), DateTime.Now.ToString("o"));
        Thread.Sleep(2500);
        File.WriteAllText(Path.Combine(dir, "launcher-closed.txt"), DateTime.Now.ToString("o"));
    }
}
'@

$gameSource = @'
using System;
using System.IO;
using System.Threading;
class P {
    static void Main() {
        string dir = AppDomain.CurrentDomain.BaseDirectory;
        Thread.Sleep(2500);
        File.WriteAllText(Path.Combine(dir, "played-game.txt"), DateTime.Now.ToString("o"));
    }
}
'@

function New-Exe([string]$exePath, [string]$source, [string]$srcName) {
    [void][System.IO.Directory]::CreateDirectory([System.IO.Path]::GetDirectoryName($exePath))
    $src = Join-Path $root $srcName
    [System.IO.File]::WriteAllText($src, $source)
    & $csc /nologo /target:winexe "/out:$exePath" $src | Out-Null
    if (-not (Test-Path -LiteralPath $exePath)) { throw "csc failed for $exePath" }
}

function Wait-File([string]$path, [int]$timeoutMs, [string]$label) {
    return Wait-Until { Test-Path -LiteralPath $path } $timeoutMs $label
}

function Get-WindowState($win) {
    return $win.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Current.WindowVisualState
}

function Get-ButtonText($el) {
    if (-not $el) { return "" }
    return ((Get-ElementTexts $el | Where-Object { $_ -and $_.Length -gt 1 }) -join "|")
}

try {
    if (Test-Path -LiteralPath $settingsFile) { $settingsBackup = Get-Content -LiteralPath $settingsFile -Raw }
    if (Test-Path -LiteralPath $root) { throw "Refusing to run: $root exists." }

    Write-Host "Compiling dummy launcher, helper and game executables under $root ..."
    New-Exe $helperExe $helperSource "dummy_helper.cs"
    New-Exe $launcherExe $launcherSource "dummy_launcher.cs"
    New-Exe $gameExe $gameSource "dummy_game.cs"

    [void](New-Item -ItemType Directory -Force -Path $settingsDir)
    $ini = "# test`r`ncustom.nte=$nte`r`n"
    [System.IO.File]::WriteAllText($settingsFile, $ini, (New-Object System.Text.UTF8Encoding $false))

    $app = Start-App $Exe
    $p = $app.Process; $win = $app.Window

    $ready = Wait-Until {
        $b = Find-ById $win 'Play_nte'
        [bool]($b -and $b.Current.IsEnabled -and (Get-ButtonText $b) -match 'Buka NTE')
    } 90000 'dummy NTE card ready'
    if (-not $ready) { throw "NTE card never became ready" }
    Check ((Get-WindowState $win) -eq [System.Windows.Automation.WindowVisualState]::Normal) "window starts in Normal state"

    # ---- 1. Launcher mode, where the started bootstrap exits but its child keeps running ----
    Write-Host "Clicking primary (dummy bootstrap launcher + helper) ..."
    (Find-ById $win 'Play_nte').GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    $minimized = Wait-Until { (Get-WindowState $win) -eq [System.Windows.Automation.WindowVisualState]::Minimized } 5000 'window minimizes when the launcher starts'
    Check $minimized "window minimizes when the official launcher starts"
    $started = Wait-File $launcherStarted 8000 'dummy launcher started'
    $closed = Wait-File $launcherClosed 8000 'dummy bootstrap exited'
    Check ($started -and $closed) "dummy bootstrap launcher ran and exited while its helper is still alive"
    Start-Sleep -Milliseconds 3700
    $stillMin = ((Get-WindowState $win) -eq [System.Windows.Automation.WindowVisualState]::Minimized)
    Check ($stillMin -and -not (Test-Path -LiteralPath $helperClosed)) "window stays minimized after the bootstrap exits while its helper is still running"
    $helperDone = Wait-File $helperClosed 12000 'dummy helper finished'
    $restored = Wait-Until { (Get-WindowState $win) -eq [System.Windows.Automation.WindowVisualState]::Normal } 12000 'window restored after helper closed'
    Check ($helperDone -and $restored) "window comes back by itself after the launcher process tree has closed"
    $p.Refresh()
    Check (-not $p.HasExited) "app process is still alive after restoring"
    foreach ($f in @($launcherStarted, $launcherClosed, $helperClosed)) { Remove-Item -LiteralPath $f -Force -ErrorAction SilentlyContinue }

    # ---- 2. Direct game launch ----
    Write-Host "Clicking 'Main terus' (dummy game, 2.5 s) ..."
    (Find-ById $win 'Launcher_nte').GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    $minimized = Wait-Until { (Get-WindowState $win) -eq [System.Windows.Automation.WindowVisualState]::Minimized } 5000 'window minimizes when the game starts'
    Check $minimized "window minimizes when a game is started directly"
    $played = Wait-File $gamePlayed 8000 'dummy game finished'
    $restored = Wait-Until { (Get-WindowState $win) -eq [System.Windows.Automation.WindowVisualState]::Normal } 12000 'window restored after game closed'
    Check ($played -and $restored) "window comes back by itself after the game has closed"
    Remove-Item -LiteralPath $gamePlayed -Force -ErrorAction SilentlyContinue

    # ---- 3. Maximized window keeps its maximized state after returning ----
    $winPattern = $win.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern)
    $winPattern.SetWindowVisualState([System.Windows.Automation.WindowVisualState]::Maximized)
    Start-Sleep -Milliseconds 900
    $maxOk = Wait-Until { (Get-WindowState $win) -eq [System.Windows.Automation.WindowVisualState]::Maximized } 4000 'window maximized'
    Check $maxOk "window can be maximized before launching"
    (Find-ById $win 'Launcher_nte').GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    $minimized = Wait-Until { (Get-WindowState $win) -eq [System.Windows.Automation.WindowVisualState]::Minimized } 5000 'maximized window minimizes when the game starts'
    $restoredMax = Wait-Until { (Get-WindowState $win) -eq [System.Windows.Automation.WindowVisualState]::Maximized } 12000 'maximized window restored after game closed'
    Check ($minimized -and $restoredMax) "a maximized window minimizes and returns maximized"
    $winPattern.SetWindowVisualState([System.Windows.Automation.WindowVisualState]::Normal)
    Start-Sleep -Milliseconds 500
}
catch {
    $script:fail++
    Write-Host "FAIL  exception: $($_.Exception.Message)"
    Write-Host $_.ScriptStackTrace
}
finally {
    if ($app -and $app.Process -and -not $app.Process.HasExited) { Stop-Process -Id $app.Process.Id -Force -ErrorAction SilentlyContinue }
    # Make sure no dummy helper outlives the test and keeps the folder locked.
    try {
        Get-WmiObject Win32_Process -Filter "Name='NTEHelper.exe'" | Where-Object { $_.ExecutablePath -and $_.ExecutablePath.StartsWith($root, [System.StringComparison]::OrdinalIgnoreCase) } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
    } catch { }
    Get-Process AnimeGamesLauncher -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith($root, [System.StringComparison]::OrdinalIgnoreCase) } | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 700
    for ($i = 0; $i -lt 6 -and (Test-Path -LiteralPath $root); $i++) {
        try { Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction Stop } catch { Start-Sleep -Milliseconds 500 }
    }
    if ($null -eq $settingsBackup) {
        if (Test-Path -LiteralPath $settingsFile) { Remove-Item -LiteralPath $settingsFile -Force }
        if ((Test-Path -LiteralPath $settingsDir) -and -not (Get-ChildItem -LiteralPath $settingsDir -Force)) { Remove-Item -LiteralPath $settingsDir -Force }
    } else {
        [System.IO.File]::WriteAllText($settingsFile, $settingsBackup, (New-Object System.Text.UTF8Encoding $false))
    }
    if (Test-Path -LiteralPath $root) { Write-Host "WARNING leftover: $root" }
}
Write-Host "RETURN RESULT: $($script:pass) passed, $($script:fail) failed"
if ($script:fail -gt 0) { exit 1 }
