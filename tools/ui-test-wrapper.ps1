# GUI test for wrapper (launcher) mode, using a DUMMY Neverness To Everness folder registered
# through settings.ini. The dummy launcher and game executables are tiny real .exe files that
# only write a marker file, so no real launcher or game is ever started.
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
$root = "E:\AGLTest_wrap_$id"
$nte = Join-Path $root "Neverness To Everness"
$launcherExe = Join-Path $nte "NTEGlobalLauncher.exe"
$gameExe = Join-Path $nte "Client\WindowsNoEditor\HT\Binaries\Win64\HTGame.exe"
$launcherMarker = Join-Path $nte "launched-launcher.txt"
$gameMarker = Join-Path (Split-Path -Parent $gameExe) "launched-game.txt"
$settingsDir = Join-Path $env:APPDATA "AnimeGamesLauncher"
$settingsFile = Join-Path $settingsDir "settings.ini"
$settingsBackup = $null
$app = $null

function New-MarkerExe([string]$exePath, [string]$markerName) {
    [void][System.IO.Directory]::CreateDirectory([System.IO.Path]::GetDirectoryName($exePath))
    $src = Join-Path $root ("dummy_" + [System.IO.Path]::GetFileNameWithoutExtension($exePath) + ".cs")
    $code = 'using System; using System.IO; class P { static void Main() { File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "' + $markerName + '"), "ok"); } }'
    [System.IO.File]::WriteAllText($src, $code)
    & $csc /nologo /target:winexe "/out:$exePath" $src | Out-Null
    if (-not (Test-Path -LiteralPath $exePath)) { throw "csc failed for $exePath" }
}

function Wait-File([string]$path, [int]$timeoutMs, [string]$label) {
    return Wait-Until { Test-Path -LiteralPath $path } $timeoutMs $label
}

function Get-WindowState($win) {
    return $win.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Current.WindowVisualState
}

function Wait-Restored($win, [int]$timeoutMs, [string]$label) {
    return Wait-Until { (Get-WindowState $win) -eq [System.Windows.Automation.WindowVisualState]::Normal } $timeoutMs $label
}

# Button content is a StackPanel (glyph + caption), so UIA does not aggregate a Name; read the child text blocks.
function Get-ButtonText($el) {
    if (-not $el) { return "" }
    return ((Get-ElementTexts $el | Where-Object { $_ -and $_.Length -gt 1 }) -join "|")
}

try {
    if (Test-Path -LiteralPath $settingsFile) { $settingsBackup = Get-Content -LiteralPath $settingsFile -Raw }
    if (Test-Path -LiteralPath $root) { throw "Refusing to run: $root exists." }

    Write-Host "Compiling dummy launcher and game executables under $root ..."
    New-MarkerExe $launcherExe "launched-launcher.txt"
    New-MarkerExe $gameExe "launched-game.txt"

    [void](New-Item -ItemType Directory -Force -Path $settingsDir)
    $ini = "# test`r`ncustom.nte=$nte`r`n"
    [System.IO.File]::WriteAllText($settingsFile, $ini, (New-Object System.Text.UTF8Encoding $false))

    $app = Start-App $Exe
    $p = $app.Process; $win = $app.Window

    $ok = Wait-Until {
        $b = Find-ById $win 'Play_nte'
        [bool]($b -and $b.Current.IsEnabled -and (Get-ButtonText $b) -match 'Buka NTE')
    } 90000 'dummy NTE primary button reads Buka NTE'
    Check $ok "wrapper mode is the default: NTE primary button is 'Buka NTE' and enabled"
    $ghost = Find-ById $win 'Launcher_nte'
    Check ($ghost -and (-not $ghost.Current.IsOffscreen) -and $ghost.Current.Name -eq 'Main terus') "ghost button reads 'Main terus' and is visible"
    Check ((Get-Content -LiteralPath $settingsFile -Raw) -notmatch 'launch_mode') "no launch_mode saved yet (default used)"
    $genshinPlay = Find-ById $win 'Play_genshin'
    $genshinText = Get-ButtonText $genshinPlay
    Check ($genshinPlay -and $genshinText -match 'Buka HoYoPlay') "real Genshin card primary reads 'Buka HoYoPlay' ($genshinText)"
    $genshinGhost = Find-ById $win 'Launcher_genshin'
    Check ($genshinGhost -and $genshinGhost.Current.Name -eq 'Main terus') "real Genshin ghost button is 'Main terus'"

    Write-Host "Clicking primary (should start the dummy launcher) ..."
    $playBtn = Find-ById $win 'Play_nte'
    $playBtn.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    $minimized = Wait-Until { (Get-WindowState $win) -eq [System.Windows.Automation.WindowVisualState]::Minimized } 5000 'window minimizes when the launcher starts'
    $launched = Wait-File $launcherMarker 8000 'dummy launcher started'
    Check $launched "primary button started the launcher executable"
    Check (-not (Test-Path -LiteralPath $gameMarker)) "game executable was NOT started by the primary button"
    Remove-Item -LiteralPath $launcherMarker -Force -ErrorAction SilentlyContinue
    $restored = Wait-Restored $win 12000 'window returns after the dummy launcher closes'
    Check ($minimized -and $restored) "window minimizes while the launcher runs and comes back after it closes"

    Write-Host "Clicking 'Main terus' (should start the dummy game exe directly) ..."
    $ghost.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    $minimized = Wait-Until { (Get-WindowState $win) -eq [System.Windows.Automation.WindowVisualState]::Minimized } 5000 'window minimizes when the game starts'
    $direct = Wait-File $gameMarker 8000 'dummy game started'
    Check $direct "ghost button started the game executable directly"
    Check (-not (Test-Path -LiteralPath $launcherMarker)) "launcher was not started by 'Main terus'"
    Remove-Item -LiteralPath $gameMarker -Force -ErrorAction SilentlyContinue
    $restored = Wait-Restored $win 12000 'window returns after the dummy game closes'
    Check ($minimized -and $restored) "window minimizes while the game runs and comes back after it closes"

    Write-Host "Switching the header toggle OFF (direct mode) ..."
    $toggle = Find-ById $win 'LauncherModeToggle'
    Check ($toggle.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -eq [System.Windows.Automation.ToggleState]::On) "header toggle starts ON"
    $toggle.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
    $offOk = Wait-Until {
        $b = Find-ById $win 'Play_nte'
        $g = Find-ById $win 'Launcher_nte'
        $t = Get-ButtonText $b
        [bool]($b -and $t -match 'Main' -and $t -notmatch 'Buka' -and $g -and $g.Current.Name -eq 'Buka Launcher NTE')
    } 6000 'cards switch to direct mode'
    Check $offOk "primary becomes 'Main' and ghost becomes 'Buka Launcher NTE'"
    Check ((Get-Content -LiteralPath $settingsFile -Raw) -match 'launch_mode=direct') "launch_mode=direct saved"
    $genshinPlay = Find-ById $win 'Play_genshin'
    $genshinText = Get-ButtonText $genshinPlay
    Check ($genshinText -match 'Main' -and $genshinText -notmatch 'Buka') "real Genshin card primary becomes 'Main' ($genshinText)"

    $playBtn = Find-ById $win 'Play_nte'
    $playBtn.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    $direct2 = Wait-File $gameMarker 8000 'dummy game started in direct mode'
    Check $direct2 "in direct mode the primary button starts the game executable"
    Check (-not (Test-Path -LiteralPath $launcherMarker)) "launcher not started in direct mode"
    Remove-Item -LiteralPath $gameMarker -Force -ErrorAction SilentlyContinue
    [void](Wait-Restored $win 12000 'window returns after the dummy game closes (direct mode)')

    Write-Host "Switching the header toggle back ON (wrapper mode) ..."
    $toggle.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
    $onOk = Wait-Until {
        $b = Find-ById $win 'Play_nte'
        $g = Find-ById $win 'Launcher_nte'
        [bool]($b -and (Get-ButtonText $b) -match 'Buka NTE' -and $g -and $g.Current.Name -eq 'Main terus')
    } 6000 'cards switch back to wrapper mode'
    Check $onOk "primary returns to 'Buka NTE' and ghost to 'Main terus'"
    Check ((Get-Content -LiteralPath $settingsFile -Raw) -match 'launch_mode=launcher') "launch_mode=launcher saved"

    $ghost = Find-ById $win 'Launcher_nte'
    $ghost.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    $direct3 = Wait-File $gameMarker 8000 'dummy game started via Main terus in wrapper mode'
    Check $direct3 "'Main terus' still starts the game directly in wrapper mode"
    [void](Wait-Restored $win 12000 'window returns after the dummy game closes (wrapper mode)')
    Start-Sleep -Milliseconds 500

    Capture-Window $app.Hwnd (Join-Path $env:TEMP 'agl-wrapper-after.png') | Out-Null
}
catch {
    $script:fail++
    Write-Host "FAIL  exception: $($_.Exception.Message)"
    Write-Host $_.ScriptStackTrace
}
finally {
    if ($app -and $app.Process -and -not $app.Process.HasExited) { Stop-Process -Id $app.Process.Id -Force -ErrorAction SilentlyContinue }
    Start-Sleep -Milliseconds 600
    try { if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force } } catch { Write-Host "cleanup failed: $root : $($_.Exception.Message)" }
    if ($null -eq $settingsBackup) {
        if (Test-Path -LiteralPath $settingsFile) { Remove-Item -LiteralPath $settingsFile -Force }
        if ((Test-Path -LiteralPath $settingsDir) -and -not (Get-ChildItem -LiteralPath $settingsDir -Force)) { Remove-Item -LiteralPath $settingsDir -Force }
    } else {
        [System.IO.File]::WriteAllText($settingsFile, $settingsBackup, (New-Object System.Text.UTF8Encoding $false))
    }
    if (Test-Path -LiteralPath $root) { Write-Host "WARNING leftover: $root" }
}
Write-Host "WRAPPER RESULT: $($script:pass) passed, $($script:fail) failed"
if ($script:fail -gt 0) { exit 1 }
