# GUI tests for the remaining move modes, using small DUMMY games via settings.ini:
#   Phase A: move with junction switched OFF (old location must be deleted, preference saved as 0).
#   Phase B: cancel while copying (source must stay intact, partial destination cleaned).
# Restores settings.ini and deletes every test artefact at the end.
param(
    [string]$Exe = (Join-Path $PSScriptRoot "..\tests\ui-build\AnimeGamesLauncher.exe"),
    [string]$OutDir = (Join-Path $PSScriptRoot "ui")
)
. (Join-Path $PSScriptRoot "ui-lib.ps1")
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

$script:pass = 0
$script:fail = 0
$script:skip = 0
function Check([bool]$cond, [string]$label) {
    if ($cond) { $script:pass++; Write-Host "PASS  $label" }
    else { $script:fail++; Write-Host "FAIL  $label" }
}

function Write-DummyFile([string]$path, [int]$sizeBytes) {
    [void][System.IO.Directory]::CreateDirectory([System.IO.Path]::GetDirectoryName($path))
    $buf = New-Object byte[] 1048576
    $rnd = New-Object System.Random 77
    $rnd.NextBytes($buf)
    $fs = [System.IO.File]::Create($path)
    try {
        $left = $sizeBytes
        while ($left -gt 0) {
            $n = [Math]::Min($left, $buf.Length)
            $fs.Write($buf, 0, $n)
            $left -= $n
        }
    } finally { $fs.Dispose() }
}

function Remove-TreeSafe([string]$path) {
    if (-not [System.IO.Directory]::Exists($path)) { return }
    $item = Get-Item -LiteralPath $path -Force
    if (($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) { Remove-Junction $path; return }
    Get-ChildItem -LiteralPath $path -Force -Recurse -ErrorAction SilentlyContinue | ForEach-Object {
        try { $_.Attributes = [System.IO.FileAttributes]::Normal } catch { }
    }
    [System.IO.Directory]::Delete($path, $true)
}

function Is-Junction([string]$path) {
    if (-not [System.IO.Directory]::Exists($path)) { return $false }
    return ((Get-Item -LiteralPath $path -Force).Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0
}

$id = [Guid]::NewGuid().ToString("N").Substring(0, 8)
$rootE = "E:\AGLTest_$id"
$ppSrc = Join-Path $rootE "Petit Planet Game"
$spSrc = Join-Path $rootE "SilverPalaceGamesGlobal"
$ppDst = "G:\Petit Planet Game"
$spDst = "G:\SilverPalaceGamesGlobal"
$settingsDir = Join-Path $env:APPDATA "AnimeGamesLauncher"
$settingsFile = Join-Path $settingsDir "settings.ini"
$settingsBackup = $null
$app = $null

foreach ($p in @($ppDst, $spDst, $ppSrc, $spSrc)) {
    if (Test-Path -LiteralPath $p) { throw "Refusing to run: $p already exists." }
}

function Start-TestApp {
    if ($app -and $app.Process -and -not $app.Process.HasExited) { Stop-Process -Id $app.Process.Id -Force -ErrorAction SilentlyContinue; Start-Sleep -Milliseconds 500 }
    $script:app = Start-App $Exe
    $ok = Wait-Until { $b = Find-ById $script:app.Window 'Move_silverpalace'; $b -and $b.Current.IsEnabled } 90000 'library ready'
    return $ok
}

try {
    if (Test-Path -LiteralPath $settingsFile) { $settingsBackup = Get-Content -LiteralPath $settingsFile -Raw }

    Write-Host "Creating dummy games under $rootE ..."
    Write-DummyFile (Join-Path $ppSrc "PetitPlanet.exe") 65536
    for ($i = 0; $i -lt 8; $i++) { Write-DummyFile (Join-Path $ppSrc ("PetitPlanet_Data\data_{0}.assets" -f $i)) (4MB) }
    Write-DummyFile (Join-Path $spSrc "Silver Palace\SilverPalaceClient.exe") 65536
    for ($i = 0; $i -lt 400; $i++) { Write-DummyFile (Join-Path $spSrc ("Silver Palace\StreamingAssets\pak_{0:D3}.bin" -f $i)) (4MB) }

    [void](New-Item -ItemType Directory -Force -Path $settingsDir)
    $ini = "# test`r`ncustom.petitplanet=$ppSrc`r`ncustom.silverpalace=$spSrc`r`n"
    [System.IO.File]::WriteAllText($settingsFile, $ini, (New-Object System.Text.UTF8Encoding $false))

    # ------------------------------------------------------------------
    # Phase A: move Petit Planet to G: WITHOUT junction
    # ------------------------------------------------------------------
    Write-Host "`n=== Phase A: move without junction ==="
    Check (Start-TestApp) "library ready (phase A)"
    $p = $app.Process; $win = $app.Window; $hwnd = $app.Hwnd

    Activate-Element (Find-ById $win 'Move_petitplanet') | Out-Null
    $open = Wait-Until { $t = Find-ById $win 'MoveTitleText'; $t -and $t.Current.BoundingRectangle.Width -gt 0 -and $t.Current.Name -like '*Petit Planet*' } 10000 'dialog open'
    Check $open "Petit Planet move dialog opened"
    Start-Sleep -Milliseconds 500
    $plan1 = (Get-ElementTexts $win) -join "`n"
    Check ($plan1 -match [regex]::Escape($ppDst) -and $plan1 -match 'junction dikekalkan di lokasi lama') "default target G: with junction plan"
    $toggle = Find-ById $win 'MoveJunctionToggle'
    Check ($toggle.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -eq [System.Windows.Automation.ToggleState]::On) "junction toggle starts ON"

    $toggle.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
    Start-Sleep -Milliseconds 600
    $plan2 = (Get-ElementTexts $win) -join "`n"
    $hint2 = Get-Name $win 'MoveHintText'
    Check ($plan2 -match 'tanpa junction \(lokasi lama dipadam\)') "plan text switches to no-junction"
    Check ($hint2 -match 'Tanpa junction') "hint warns about no junction: $hint2"
    $iniMid = Get-Content -LiteralPath $settingsFile -Raw
    Check ($iniMid -match 'junction=0') "junction preference saved as 0"
    Capture-Window $hwnd (Join-Path $OutDir 'e2e-modes-nojunction-dialog.png') | Out-Null

    (Find-ById $win 'StartMoveButton').GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    $rt = $null
    $shown = Wait-Until { $rt = Find-ById $win 'ResultTitle'; [bool]($rt -and -not $rt.Current.IsOffscreen -and $rt.Current.Name.Length -gt 0) } 60000 'result overlay (phase A)'
    Check $shown "result overlay shown"
    Start-Sleep -Milliseconds 400
    Write-Host "  ResultTitle    = $(Get-Name $win 'ResultTitle')"
    Write-Host "  ResultSubtitle = $(Get-Name $win 'ResultSubtitle')"
    Write-Host "  ResultJunction = $(Get-Name $win 'ResultJunctionText')"
    Check ((Get-Name $win 'ResultTitle') -eq 'Pemindahan selesai!') "move succeeded"
    Check ((Get-Name $win 'ResultToText') -eq $ppDst) "destination is $ppDst"
    Check ((Get-Name $win 'ResultJunctionText') -match 'Tiada junction') "result says no junction"
    Check (-not (Test-Path -LiteralPath $ppSrc)) "old location deleted (no junction)"
    Check ((Test-Path -LiteralPath (Join-Path $ppDst "PetitPlanet_Data\data_7.assets")) -and ((Get-Item -LiteralPath (Join-Path $ppDst "PetitPlanet_Data\data_7.assets")).Length -eq (4MB))) "files exist at new location"
    Check ((Get-Content -LiteralPath $settingsFile -Raw) -match ("custom\.petitplanet=" + [regex]::Escape($ppDst))) "settings updated to new location"
    Capture-Window $hwnd (Join-Path $OutDir 'e2e-modes-nojunction-result.png') | Out-Null

    Activate-Element (Find-ById $win 'ResultSecondaryButton') | Out-Null
    $rescan = Wait-Until { $t = (Get-ElementTexts $win) -join "`n"; $t.Contains($ppDst) } 30000 'library shows G: path'
    Check $rescan "library card updated to $ppDst"
    $ready = Wait-Until { $b = Find-ById $win 'Move_petitplanet'; $b -and $b.Current.IsEnabled } 60000 'Move_petitplanet enabled again'
    Check $ready "card can move again"

    # Turn junction preference back ON through the dialog and confirm it is persisted.
    Activate-Element (Find-ById $win 'Move_petitplanet') | Out-Null
    [void](Wait-Until { $t = Find-ById $win 'MoveTitleText'; $t -and $t.Current.BoundingRectangle.Width -gt 0 } 8000 'dialog reopen')
    Start-Sleep -Milliseconds 500
    $toggle = Find-ById $win 'MoveJunctionToggle'
    Check ($toggle.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -eq [System.Windows.Automation.ToggleState]::Off) "reopened dialog remembers junction OFF"
    $toggle.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
    Start-Sleep -Milliseconds 600
    Check ((Get-Content -LiteralPath $settingsFile -Raw) -match 'junction=1') "junction preference saved back as 1"
    Check (((Get-ElementTexts $win) -join "`n") -match 'junction dikekalkan di lokasi lama') "plan shows junction again"
    Activate-Element (Find-ById $win 'MoveXButton') | Out-Null
    $closed = Wait-Until { $t = Find-ById $win 'MoveTitleText'; [bool](-not $t -or $t.Current.IsOffscreen) } 4000 'dialog closed by X'
    Check $closed "X button closes the dialog"

    # ------------------------------------------------------------------
    # Phase B: cancel a move in progress
    # ------------------------------------------------------------------
    Write-Host "`n=== Phase B: cancel while copying ==="
    $p = $app.Process; $win = $app.Window; $hwnd = $app.Hwnd
    Activate-Element (Find-ById $win 'Move_silverpalace') | Out-Null
    $open = Wait-Until { $t = Find-ById $win 'MoveTitleText'; $t -and $t.Current.BoundingRectangle.Width -gt 0 -and $t.Current.Name -like '*Silver Palace*' } 10000 'SP dialog open'
    Check $open "Silver Palace move dialog opened"
    Start-Sleep -Milliseconds 500
    $planB = (Get-ElementTexts $win) -join "`n"
    Check ($planB -match 'Langkah 1' -and $planB -match [regex]::Escape($spDst)) "planned destination is $spDst"
    Check ($planB -match 'akan dipindah' -and $planB -match '1\.5\d GB') "dummy size shown in plan: $((($planB -split "`n") | Where-Object { $_ -match 'akan dipindah' }) -join ' ')"
    # Cache the progress elements so polling stays fast enough to cancel during the copy.
    $phaseEl = Find-ById $win 'ProgressPhaseText'
    $cancelEl = Find-ById $win 'CancelButton'
    $rtEl = Find-ById $win 'ResultTitle'
    (Find-ById $win 'StartMoveButton').GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()

    $clicked = $false
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $shot = $false
    $seenPhases = @()
    while ($sw.ElapsedMilliseconds -lt 60000) {
        $titleNow = $rtEl.Current.Name
        $rtOff = $rtEl.Current.IsOffscreen
        if (-not $rtOff -and $titleNow.Length -gt 0) { break }
        $phaseName = $phaseEl.Current.Name
        if ($seenPhases -notcontains $phaseName) { $seenPhases += $phaseName }
        if (-not $phaseEl.Current.IsOffscreen) {
            if (-not $shot -and $phaseName -eq 'Menyalin fail') {
                Capture-Window $hwnd (Join-Path $OutDir 'e2e-modes-cancel-progress.png') | Out-Null
                $shot = $true
            }
            if (-not $clicked -and $phaseName -eq 'Menyalin fail' -and $cancelEl.Current.IsEnabled) {
                $cancelEl.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
                $clicked = $true
                Write-Host "  clicked Batalkan at $(Get-Name $win 'ProgressPercent')"
            }
        }
        Start-Sleep -Milliseconds 25
    }
    Write-Host "  phases seen during move: $($seenPhases -join ', ')"
    $titleB = ""
    for ($try = 0; $try -lt 10; $try++) {
        $titleB = Get-Name $win 'ResultTitle'
        if ($titleB -ne '(missing)') { break }
        Start-Sleep -Milliseconds 200
    }
    $shownB = $titleB -and $titleB -ne '(missing)'
    Check $shownB "result overlay shown after cancel"
    if ($shownB) {
        Write-Host "  ResultTitle    = $titleB"
        Write-Host "  ResultSubtitle = $(Get-Name $win 'ResultSubtitle')"
        Capture-Window $hwnd (Join-Path $OutDir 'e2e-modes-cancel-result.png') | Out-Null
        if ($titleB -eq 'Pemindahan selesai!') {
            $script:skip++
            Write-Host "SKIP  copy finished before Batalkan could be clicked (disk too fast)"
        } else {
            Check ($clicked) "Batalkan was clicked during copy"
            Check ($titleB -eq 'Pemindahan dibatalkan') "result title is cancelled"
            Check ((Get-Name $win 'ResultSubtitle') -match 'Folder asal tidak diubah') "subtitle says source unchanged"
            Check ((Test-Path -LiteralPath (Join-Path $spSrc "Silver Palace\StreamingAssets\pak_399.bin")) -and -not (Is-Junction $spSrc)) "source folder intact and not a junction"
            Check (-not (Test-Path -LiteralPath $spDst)) "partial destination removed ($spDst)"
            Check ((Get-Content -LiteralPath $settingsFile -Raw) -match ("custom\.silverpalace=" + [regex]::Escape($spSrc))) "settings still point at the original source for the cancelled move"
            Activate-Element (Find-ById $win 'ResultSecondaryButton') | Out-Null
            Start-Sleep -Milliseconds 600
            $afterCancel = (Get-ElementTexts $win) -join "`n"
            Check ($afterCancel.Contains($spSrc)) "library still shows original path"
        }
    }
}
catch {
    $script:fail++
    Write-Host "FAIL  exception: $($_.Exception.Message)"
    Write-Host $_.ScriptStackTrace
}
finally {
    if ($app -and $app.Process -and -not $app.Process.HasExited) { Stop-Process -Id $app.Process.Id -Force -ErrorAction SilentlyContinue }
    Start-Sleep -Milliseconds 500
    foreach ($j in @($spSrc, $ppSrc)) {
        try { if (Is-Junction $j) { Remove-Junction $j } } catch { Write-Host "cleanup junction failed: $j : $($_.Exception.Message)" }
    }
    foreach ($d in @($spDst, $ppDst, $rootE)) {
        try { Remove-TreeSafe $d } catch { Write-Host "cleanup failed: $d : $($_.Exception.Message)" }
    }
    if ($null -eq $settingsBackup) {
        if (Test-Path -LiteralPath $settingsFile) { Remove-Item -LiteralPath $settingsFile -Force }
        if ((Test-Path -LiteralPath $settingsDir) -and -not (Get-ChildItem -LiteralPath $settingsDir -Force)) { Remove-Item -LiteralPath $settingsDir -Force }
    } else {
        [System.IO.File]::WriteAllText($settingsFile, $settingsBackup, (New-Object System.Text.UTF8Encoding $false))
    }
    foreach ($p in @($ppDst, $spDst, $ppSrc, $spSrc, $rootE)) {
        if (Test-Path -LiteralPath $p) { Write-Host "WARNING leftover: $p" }
    }
}
Write-Host "MODES RESULT: $($script:pass) passed, $($script:fail) failed, $($script:skip) skipped"
if ($script:fail -gt 0 -or $script:skip -gt 0) { exit 1 }
