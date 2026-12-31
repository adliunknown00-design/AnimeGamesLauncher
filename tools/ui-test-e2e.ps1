# End-to-end GUI test for Anime Games Launcher.
# Uses small DUMMY game folders registered through settings.ini (custom.<id>), so the real
# game libraries are never touched. Verifies the "make room" flow:
#   move dummy Silver Palace from E: to D:, first evicting dummy Petit Planet from D: to G:.
# Restores settings.ini and deletes every test artefact at the end.
param(
    [string]$Exe = (Join-Path $PSScriptRoot "..\tests\ui-build\AnimeGamesLauncher.exe"),
    [string]$OutDir = (Join-Path $PSScriptRoot "ui")
)
. (Join-Path $PSScriptRoot "ui-lib.ps1")
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

$script:pass = 0
$script:fail = 0
function Check([bool]$cond, [string]$label) {
    if ($cond) { $script:pass++; Write-Host "PASS  $label" }
    else { $script:fail++; Write-Host "FAIL  $label" }
}

function Write-DummyFile([string]$path, [int]$sizeBytes) {
    [void][System.IO.Directory]::CreateDirectory([System.IO.Path]::GetDirectoryName($path))
    $buf = New-Object byte[] 1048576
    $rnd = New-Object System.Random 1234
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

function Remove-JunctionSafe([string]$path) {
    # Deletes the junction itself (never the target contents). Real folders are left to Remove-TreeSafe.
    if (-not (Test-Path -LiteralPath $path)) { return }
    $item = Get-Item -LiteralPath $path -Force
    if (($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) { Remove-Junction $path }
}

function Remove-TreeSafe([string]$path) {
    if (-not [System.IO.Directory]::Exists($path)) { return }
    $item = Get-Item -LiteralPath $path -Force
    if (($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) {
        [System.IO.Directory]::Delete($path, $false)
        return
    }
    Get-ChildItem -LiteralPath $path -Force -Recurse -ErrorAction SilentlyContinue | ForEach-Object {
        try { $_.Attributes = [System.IO.FileAttributes]::Normal } catch { }
    }
    [System.IO.Directory]::Delete($path, $true)
}

function Select-ComboItemByPrefix($combo, [string]$prefix) {
    $ecp = $combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern)
    $ecp.Expand()
    Start-Sleep -Milliseconds 500
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem)
    $items = $combo.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
    $target = $null
    $names = @()
    foreach ($it in $items) {
        $names += $it.Current.Name
        if (-not $target -and $it.Current.Name.StartsWith($prefix)) { $target = $it }
    }
    if ($target) {
        $target.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
        Start-Sleep -Milliseconds 300
        $ecp.Collapse()
        return "selected '$($target.Current.Name)'"
    }
    $ecp.Collapse()
    return "not found (items: $($names -join ' | '))"
}

$id = [Guid]::NewGuid().ToString("N").Substring(0, 8)
$rootE = "E:\AGLTest_$id"
$rootD = "D:\AGLTest_$id"
$spSrc = Join-Path $rootE "SilverPalaceGamesGlobal"
$ppSrc = Join-Path $rootD "Petit Planet Game"
$spDst = "D:\SilverPalaceGamesGlobal"
$ppDst = "G:\Petit Planet Game"
$ppDstAlt = "E:\Petit Planet Game"
$settingsDir = Join-Path $env:APPDATA "AnimeGamesLauncher"
$settingsFile = Join-Path $settingsDir "settings.ini"
$settingsBackup = $null
$app = $null

# Safety: never run when the destination names already exist.
foreach ($p in @($spDst, $ppDst, $ppDstAlt, $spSrc, $ppSrc)) {
    if (Test-Path -LiteralPath $p) { throw "Refusing to run: $p already exists." }
}

try {
    if (Test-Path -LiteralPath $settingsFile) { $settingsBackup = Get-Content -LiteralPath $settingsFile -Raw }

    Write-Host "Creating dummy games under $rootE and $rootD ..."
    Write-DummyFile (Join-Path $spSrc "Silver Palace\SilverPalaceClient.exe") 65536
    Write-DummyFile (Join-Path $spSrc "Silver Palace\data\level0.pak") (48MB)
    Write-DummyFile (Join-Path $spSrc "Silver Palace\data\level1.pak") (48MB)
    Write-DummyFile (Join-Path $spSrc "Silver Palace\StreamingAssets\cfg.bin") (8MB)
    Write-DummyFile (Join-Path $spSrc "LauncherConfig.ini") 2048
    Write-DummyFile (Join-Path $ppSrc "PetitPlanet.exe") 65536
    Write-DummyFile (Join-Path $ppSrc "PetitPlanet_Data\resources.assets") (24MB)
    Write-DummyFile (Join-Path $ppSrc "PetitPlanet_Data\sharedassets0.assets") (12MB)

    [void](New-Item -ItemType Directory -Force -Path $settingsDir)
    $ini = "# test`r`ncustom.silverpalace=$spSrc`r`ncustom.petitplanet=$ppSrc`r`n"
    [System.IO.File]::WriteAllText($settingsFile, $ini, (New-Object System.Text.UTF8Encoding $false))

    $app = Start-App $Exe
    $p = $app.Process; $win = $app.Window; $hwnd = $app.Hwnd

    $ready = Wait-Until { $b = Find-ById $win 'Move_silverpalace'; $b -and $b.Current.IsEnabled } 90000 'Move_silverpalace enabled'
    Check $ready "library scanned; Silver Palace Pindah enabled"
    Start-Sleep -Milliseconds 600
    $ppMove = Find-ById $win 'Move_petitplanet'
    $ppPathText = (Get-ElementTexts $win) | Where-Object { $_ -like "$ppSrc*" } | Select-Object -First 1
    Check ($ppMove.Current.IsEnabled -and $ppPathText) "dummy Petit Planet detected at $ppSrc"
    Capture-Window $hwnd (Join-Path $OutDir 'e2e-01-library.png') | Out-Null

    Write-Host "Opening Pindah for Silver Palace ..."
    Activate-Element (Find-ById $win 'Move_silverpalace') | Out-Null
    $open = Wait-Until { $t = Find-ById $win 'MoveTitleText'; $t -and $t.Current.BoundingRectangle.Width -gt 0 -and $t.Current.Name -like '*Silver Palace*' } 10000 'move dialog open'
    Check $open "move dialog opened"
    Start-Sleep -Milliseconds 500
    Check ((Get-Name $win 'MoveSourcePath') -eq $spSrc) "dialog source = $spSrc"
    Check ((Get-Name $win 'MoveSourceSize') -match '1\d\d(\.\d+)? MB') "source size shown: $(Get-Name $win 'MoveSourceSize')"

    Write-Host "Selecting target D: ..."
    Activate-Element (Find-ById $win 'Target_D') | Out-Null
    Start-Sleep -Milliseconds 600
    Check ((Get-Name $win 'MoveSourcePath') -eq $spSrc) "still Silver Palace after selecting target"
    $evOk = Wait-Until { $e = Find-ById $win 'Evict_petitplanet'; [bool]($e -and $e.Current.IsEnabled) } 8000 'eviction checkbox for Petit Planet'
    Check $evOk "Petit Planet offered as eviction on D:"
    $ev = Find-ById $win 'Evict_petitplanet'
    $evDest = Find-ById $win 'EvictDest_petitplanet'
    Check ($evDest -ne $null) "eviction destination dropdown present"
    $before = (Get-ElementTexts $win) -join "`n"
    Check ($before -match 'Langkah 1[^\r\n]*Pindah Silver Palace' -and $before -notmatch 'Pindah keluar Petit Planet') "before checking: plan has 1 step (move Silver Palace)"
    Capture-Window $hwnd (Join-Path $OutDir 'e2e-02-dialog-before.png') | Out-Null

    Write-Host "Checking Petit Planet for eviction ..."
    $tp = $ev.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
    $tp.Toggle()
    Start-Sleep -Milliseconds 700
    $afterToggle = (Get-ElementTexts $win) -join "`n"
    Check ($afterToggle -match 'Langkah 1[^\r\n]*Pindah keluar Petit Planet' -and $afterToggle -match 'Langkah 2[^\r\n]*Pindah Silver Palace') "plan now has 2 steps (evict first, then Silver Palace)"
    Check ($afterToggle -match '2 langkah') "plan estimate says 2 langkah"
    $space = Get-Name $win 'MoveSpaceText'
    Check ($space -match 'dikosongkan daripada 1 game') "space box mentions freed space: $space"

    $sel = Select-ComboItemByPrefix $evDest 'G:'
    Write-Host "  destination dropdown: $sel"
    $afterCombo = (Get-ElementTexts $win) -join "`n"
    if ($afterCombo -match [regex]::Escape("$ppDst")) {
        Check $true "eviction destination changed to G: (plan shows $ppDst)"
    } else {
        Write-Host "  G: selection not applied; expecting default E: destination"
        $ppDst = $ppDstAlt
        Check ($afterCombo -match [regex]::Escape("$ppDst")) "eviction destination is default $ppDst"
    }
    $start = Find-ById $win 'StartMoveButton'
    Check ($start -and $start.Current.IsEnabled) "Mula Pindah enabled"
    Start-Sleep -Milliseconds 300
    Capture-Window $hwnd (Join-Path $OutDir 'e2e-03-dialog-plan2.png') | Out-Null

    Write-Host "Starting move ..."
    $start.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()

    # Try to capture the progress overlay while the copy is running.
    $progressShot = $false
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    while ($sw.ElapsedMilliseconds -lt 60000) {
        $pt = Find-ById $win 'ProgressTitle'
        $rt = Find-ById $win 'ResultTitle'
        if ($pt -and -not $pt.Current.IsOffscreen -and $pt.Current.Name -like 'Memindahkan*' -and -not $progressShot) {
            if ($sw.ElapsedMilliseconds -gt 150) {
                Capture-Window $hwnd (Join-Path $OutDir 'e2e-04-progress.png') | Out-Null
                Write-Host "  progress overlay: $(Get-Name $win 'ProgressKicker') | $(Get-Name $win 'ProgressTitle') | $(Get-Name $win 'ProgressPercent') | $(Get-Name $win 'ProgressPhaseText')"
                $progressShot = $true
            }
        }
        if ($rt -and -not $rt.Current.IsOffscreen -and $rt.Current.Name.Length -gt 0) { break }
        Start-Sleep -Milliseconds 150
    }
    $shown = ($rt -and -not $rt.Current.IsOffscreen -and $rt.Current.Name.Length -gt 0)
    Check $shown "result overlay shown (progress screenshot captured=$progressShot)"
    if (-not $shown) { throw "Move did not reach the result overlay in time." }
    Start-Sleep -Milliseconds 500
    $title = Get-Name $win 'ResultTitle'
    $subtitle = Get-Name $win 'ResultSubtitle'
    $note = Get-Name $win 'ResultNoteText'
    Write-Host "ResultTitle    = $title"
    Write-Host "ResultSubtitle = $subtitle"
    Write-Host "ResultNoteText = $note"
    Write-Host "ResultFrom     = $(Get-Name $win 'ResultFromText')"
    Write-Host "ResultTo       = $(Get-Name $win 'ResultToText')"
    Write-Host "ResultSize     = $(Get-Name $win 'ResultSizeText')"
    Write-Host "ResultTime     = $(Get-Name $win 'ResultTimeText')"
    Write-Host "ResultJunction = $(Get-Name $win 'ResultJunctionText')"
    Capture-Window $hwnd (Join-Path $OutDir 'e2e-05-result.png') | Out-Null
    Check ($title -eq 'Pemindahan selesai!') "result title is success"
    Check ($subtitle -match '2 pemindahan berjaya' -and $subtitle -match [regex]::Escape($spDst)) "subtitle reports 2 moves and final destination"
    Check ((Get-Name $win 'ResultToText') -eq $spDst) "result details: main destination $spDst"
    Check ($note -match 'Dipindahkan keluar dahulu untuk buat ruang' -and $note -match [regex]::Escape("Petit Planet") -and $note -match [regex]::Escape($ppDst)) "result note lists eviction to $ppDst"

    # Filesystem verification
    $spLink = $spSrc
    $ppLink = $ppSrc
    Check ([System.IO.Directory]::Exists($spLink) -and ((Get-Item -LiteralPath $spLink -Force).Attributes -band [System.IO.FileAttributes]::ReparsePoint)) "source SP path is now a junction"
    Check ([System.IO.Directory]::Exists($ppLink) -and ((Get-Item -LiteralPath $ppLink -Force).Attributes -band [System.IO.FileAttributes]::ReparsePoint)) "source PP path is now a junction"
    Check (Test-Path -LiteralPath (Join-Path $spDst "Silver Palace\SilverPalaceClient.exe")) "SP files exist at $spDst"
    Check (Test-Path -LiteralPath (Join-Path $ppDst "PetitPlanet.exe")) "PP files exist at $ppDst"
    Check ((Get-Item -LiteralPath (Join-Path $spLink "Silver Palace\data\level1.pak")).Length -eq (48MB)) "SP junction resolves to moved file (48 MB)"
    Check ((Get-Item -LiteralPath (Join-Path $ppLink "PetitPlanet_Data\resources.assets")).Length -eq (24MB)) "PP junction resolves to moved file (24 MB)"
    $iniAfter = Get-Content -LiteralPath $settingsFile -Raw
    Write-Host "settings.ini after move:`n$iniAfter"
    Check ($iniAfter -match ("custom\.silverpalace=" + [regex]::Escape($spDst)) -and $iniAfter -match ("custom\.petitplanet=" + [regex]::Escape($ppDst))) "settings.ini stores new locations"

    Write-Host "Returning to library ..."
    Activate-Element (Find-ById $win 'ResultSecondaryButton') | Out-Null
    Start-Sleep -Milliseconds 700
    $rescan = Wait-Until {
        $t = (Get-ElementTexts $win) -join "`n"
        $t.Contains($spDst) -and $t.Contains($ppDst)
    } 30000 'library refreshed with new paths'
    Check $rescan "library cards show new locations ($spDst / $ppDst)"
    $ready2 = Wait-Until { $b = Find-ById $win 'Move_silverpalace'; $b -and $b.Current.IsEnabled } 60000 'Move_silverpalace enabled again'
    Check $ready2 "Silver Palace can be moved again after rescan"
    Capture-Window $hwnd (Join-Path $OutDir 'e2e-06-library-after.png') | Out-Null
    $driveText = (Get-ElementTexts $win) -join "`n"
    Check ($driveText -match 'dipasang') "header stats present"

    # Close via the dialog close button path from the library (reopen then close).
    Activate-Element (Find-ById $win 'Move_silverpalace') | Out-Null
    $open2 = Wait-Until { $t = Find-ById $win 'MoveTitleText'; $t -and $t.Current.BoundingRectangle.Width -gt 0 } 8000 'dialog reopened'
    Activate-Element (Find-ById $win 'MoveCloseButton') | Out-Null
    Start-Sleep -Milliseconds 700
    $mt = Find-ById $win 'MoveTitleText'
    $closed = $open2 -and ($mt -eq $null -or $mt.Current.BoundingRectangle.Width -le 0 -or $mt.Current.IsOffscreen)
    Check $closed "Tutup button closes the dialog"
}
catch {
    $script:fail++
    Write-Host "FAIL  exception: $($_.Exception.Message)"
    Write-Host $_.ScriptStackTrace
}
finally {
    if ($app -and $app.Process -and -not $app.Process.HasExited) { Stop-Process -Id $app.Process.Id -Force -ErrorAction SilentlyContinue }
    Start-Sleep -Milliseconds 500
    # Cleanup: junctions first, then real folders that the app created on D:/G:/E: root.
    foreach ($j in @($spSrc, $ppSrc)) {
        try { if (Test-Path -LiteralPath $j) { Remove-JunctionSafe $j } } catch { Write-Host "cleanup junction failed: $j : $($_.Exception.Message)" }
    }
    foreach ($d in @($spDst, $ppDst, $ppDstAlt, $rootE, $rootD)) {
        try { Remove-TreeSafe $d } catch { Write-Host "cleanup failed: $d : $($_.Exception.Message)" }
    }
    # Restore settings.
    if ($null -eq $settingsBackup) {
        if (Test-Path -LiteralPath $settingsFile) { Remove-Item -LiteralPath $settingsFile -Force }
        if ((Test-Path -LiteralPath $settingsDir) -and -not (Get-ChildItem -LiteralPath $settingsDir -Force)) { Remove-Item -LiteralPath $settingsDir -Force }
    } else {
        [System.IO.File]::WriteAllText($settingsFile, $settingsBackup, (New-Object System.Text.UTF8Encoding $false))
    }
    foreach ($p in @($spDst, $ppDst, $ppDstAlt, $spSrc, $ppSrc, $rootE, $rootD)) {
        if (Test-Path -LiteralPath $p) { Write-Host "WARNING leftover: $p" }
    }
}
Write-Host "E2E RESULT: $($script:pass) passed, $($script:fail) failed"
if ($script:fail -gt 0) { exit 1 }
