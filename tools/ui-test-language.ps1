# GUI test for the interface language option (Bahasa Melayu default + English).
# Switches the language from the header selector, checks XAML-bound labels, card captions,
# the move dialog and settings.ini, restarts the app to confirm persistence, then switches back.
# Restores settings.ini exactly as it was before the test.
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

$settingsDir = Join-Path $env:APPDATA "AnimeGamesLauncher"
$settingsFile = Join-Path $settingsDir "settings.ini"
$settingsBackup = $null
$app = $null

function Get-ButtonText($el) {
    if (-not $el) { return "" }
    return ((Get-ElementTexts $el | Where-Object { $_ -and $_.Length -gt 1 }) -join "|")
}

function Get-SelectedLanguage($win) {
    $combo = Find-ById $win 'LanguageComboBox'
    if (-not $combo) { return "" }
    $sp = $null
    if ($combo.TryGetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern, [ref]$sp)) {
        $sel = $sp.Current.GetSelection()
        if ($sel -and $sel.Count -gt 0) { return $sel[0].Current.Name }
    }
    return ""
}

function Select-Language($win, [string]$name) {
    $combo = Find-ById $win 'LanguageComboBox'
    if (-not $combo) { throw "LanguageComboBox not found" }
    $ec = $combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern)
    if ($ec.Current.ExpandCollapseState -ne [System.Windows.Automation.ExpandCollapseState]::Expanded) {
        $ec.Expand()
        Start-Sleep -Milliseconds 350
    }
    $cond = New-Object System.Windows.Automation.AndCondition(
        (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem)),
        (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name)))
    $item = $combo.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
    if (-not $item) { throw "Language item not found: $name" }
    $item.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Start-Sleep -Milliseconds 350
    try { $ec.Collapse() } catch { }
    Start-Sleep -Milliseconds 250
}

function Stop-App($application) {
    if (-not $application) { return }
    $p = $application.Process
    if (-not $p) { return }
    try {
        if (-not $p.HasExited) {
            $wp = $application.Window.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern)
            $wp.Close()
            [void]$p.WaitForExit(4000)
        }
    } catch { }
    try {
        if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue }
    } catch { }
    Start-Sleep -Milliseconds 500
}

function Get-AllTexts($win) {
    return @(Get-ElementTexts $win)
}

try {
    if (Test-Path -LiteralPath $settingsFile) { $settingsBackup = Get-Content -LiteralPath $settingsFile -Raw }

    # Deterministic test settings: wrapper mode, NO language key yet (must default to Bahasa Melayu).
    [void](New-Item -ItemType Directory -Force -Path $settingsDir)
    [System.IO.File]::WriteAllText($settingsFile, "# test`r`nlaunch_mode=launcher`r`n", (New-Object System.Text.UTF8Encoding $false))

    Write-Host "=== Default language (Bahasa Melayu) ==="
    $app = Start-App $Exe
    $p = $app.Process; $win = $app.Window

    $ready = Wait-Until { $b = Find-ById $win 'Move_silverpalace'; [bool]($b -and $b.Current.IsEnabled) } 90000 'library ready'
    Check $ready "library scanned"
    $libReady = Wait-Until { (Get-ButtonText (Find-ById $win 'Play_genshin')) -match 'Buka HoYoPlay' } 15000 'Genshin primary is Buka HoYoPlay'
    Check $libReady "Genshin primary button reads 'Buka HoYoPlay'"

    Check ((Get-SelectedLanguage $win) -eq 'Bahasa Melayu') "language selector defaults to Bahasa Melayu"
    Check ((Get-Name $win 'Move_silverpalace') -eq 'Pindah') "Move button reads 'Pindah'"
    Check ((Get-ButtonText (Find-ById $win 'Launcher_genshin')) -match 'Main terus') "Genshin ghost button reads 'Main terus'"
    Check ((Get-ButtonText (Find-ById $win 'Find_genshin')) -match 'Tukar lokasi') "find-folder button reads 'Tukar lokasi…'"
    Check ((Get-Name $win 'HeaderStatsText') -match 'kosong$') "header stats end with 'kosong'"
    Check ((Get-Name $win 'LibraryStatsText') -match 'daripada 8 game dipasang') "library stats read 'daripada 8 game dipasang'"
    $texts = Get-AllTexts $win
    Check ($texts -contains 'Akses, main dan pindah game anime anda antara drive dengan selamat') "Malay header subtitle shown"
    Check ($texts -contains 'Perpustakaan game') "Malay library title shown"
    Check ($texts -contains 'Klik Pindah untuk pindah game atau buat ruang di drive C: / D: dahulu') "Malay library hint shown"
    Check ($texts -contains 'Buka melalui launcher') "Malay launcher toggle label shown"
    Check ($texts -contains 'Imbas semula') "Malay refresh button shown"
    Check ($texts -contains 'LOKASI' -and $texts -contains 'SAIZ') "Malay card labels shown"
    Check ($texts -contains 'Dipasang') "Malay status 'Dipasang' shown"
    Check (($texts | Where-Object { $_ -like 'Lokasi game dikesan automatik*' }).Count -gt 0) "Malay footer note shown"
    Check ((Get-Content -LiteralPath $settingsFile -Raw) -notmatch 'language=') "no language key saved while default is used"

    Write-Host "=== Switch to English ==="
    Select-Language $win 'English'
    $english = Wait-Until { (Get-Name $win 'HeaderStatsText') -match 'free$' } 8000 'header stats switch to English'
    Check $english "header stats switched to English"
    $iniAfterEn = Get-Content -LiteralPath $settingsFile -Raw
    Check ($iniAfterEn -match 'language=en') "settings.ini stores language=en"
    Check ((Get-SelectedLanguage $win) -eq 'English') "language selector shows English"
    Check ((Get-Name $win 'Move_silverpalace') -eq 'Move') "Move button now reads 'Move'"
    Check ((Get-Name $win 'HeaderStatsText') -match '\d+ drive.*free$') "header stats read '... drive ... free'"
    Check ((Get-Name $win 'LibraryStatsText') -match 'of 8 games installed') "library stats read 'of 8 games installed'"
    $playEn = Wait-Until { (Get-ButtonText (Find-ById $win 'Play_genshin')) -match 'Open HoYoPlay' } 8000 'Genshin primary becomes Open HoYoPlay'
    Check $playEn "Genshin primary reads 'Open HoYoPlay'"
    Check ((Get-ButtonText (Find-ById $win 'Play_nte')) -match 'Open NTE') "NTE primary reads 'Open NTE' (not 'Open NTE Launcher')"
    Check ((Get-ButtonText (Find-ById $win 'Launcher_genshin')) -match 'Play directly') "ghost button reads 'Play directly'"
    Check ((Get-ButtonText (Find-ById $win 'Find_genshin')) -match 'Change location') "find-folder button reads 'Change location…'"
    $texts = Get-AllTexts $win
    Check ($texts -contains 'Access, play and move your anime games safely between drives') "English header subtitle shown"
    Check ($texts -contains 'Game library') "English library title shown"
    Check ($texts -contains 'Click Move to move a game or make room on drive C: / D: first') "English library hint shown"
    Check ($texts -contains 'Open via launcher') "English launcher toggle label shown"
    Check ($texts -contains 'Rescan') "English refresh button shown"
    Check ($texts -contains 'LOCATION' -and $texts -contains 'SIZE') "English card labels shown"
    Check ($texts -contains 'Installed') "English status 'Installed' shown"
    Check (($texts | Where-Object { $_ -like 'Game locations are detected automatically*' }).Count -gt 0) "English footer note shown"
    Check (-not ($texts -contains 'Perpustakaan game')) "Malay library title gone"
    Check (-not ($texts -contains 'Akses, main dan pindah game anime anda antara drive dengan selamat')) "Malay subtitle gone"

    Write-Host "=== Move dialog in English ==="
    Activate-Element (Find-ById $win 'Move_silverpalace') | Out-Null
    $dialogOpen = Wait-Until { (Get-Name $win 'MoveTitleText') -eq 'Move Silver Palace' } 15000 'English move dialog opens'
    Check $dialogOpen "move dialog title is 'Move Silver Palace'"
    Check ((Get-Name $win 'MoveSubtitleText') -like 'Choose a destination drive.*') "English subtitle in move dialog"
    Check ((Get-Name $win 'MoveJunctionNote') -like 'Highly recommended.*') "English junction note"
    Check ((Get-Name $win 'MoveSpaceText') -match 'Enough space on' -and (Get-Name $win 'MoveSpaceText') -match 'free') "English space box"
    $estimate = Get-Name $win 'PlanEstimateText'
    Check ($estimate -match '^1 step' -and $estimate -match 'will be moved' -and $estimate -match 'junction kept at the old location') "English plan estimate: $estimate"
    Check ((Get-Name $win 'MoveCloseButton') -eq 'Close') "dialog Close button reads 'Close'"
    Check ((Get-Name $win 'StartMoveButton') -eq 'Start Move') "dialog Start button reads 'Start Move'"
    $texts = Get-AllTexts $win
    Check ($texts -contains 'MOVE GAME') "English dialog kicker shown"
    Check (($texts | Where-Object { $_ -match 'Choose destination drive' }).Count -gt 0) "English target-drive section title shown"
    Check ($texts -contains 'Move plan') "English plan title shown"
    Check (($texts | Where-Object { $_ -match '^Step 1\b.*Move Silver Palace' }).Count -gt 0) "English plan line shown"
    Check (($texts | Where-Object { $_ -eq 'Keep original location (junction)' }).Count -gt 0) "English junction label shown"
    Activate-Element (Find-ById $win 'MoveCloseButton') | Out-Null
    $closed = Wait-Until { $t = Find-ById $win 'MoveTitleText'; [bool]($t -and $t.Current.IsOffscreen) } 8000 'dialog closed'
    Check $closed "English move dialog closes"

    Write-Host "=== Restart: English persists ==="
    Stop-App $app
    $app = Start-App $Exe
    $p = $app.Process; $win = $app.Window
    $persisted = Wait-Until { (Get-Name $win 'HeaderStatsText') -match 'free$' } 15000 'English after restart'
    Check $persisted "English header stats after restart"
    Check ((Get-SelectedLanguage $win) -eq 'English') "language selector is still English after restart"
    Check ((Get-ButtonText (Find-ById $win 'Play_genshin')) -match 'Open HoYoPlay') "Genshin primary still 'Open HoYoPlay' after restart"
    Check ((Get-Name $win 'Move_silverpalace') -eq 'Move') "Move button still 'Move' after restart"
    Check ((Get-Content -LiteralPath $settingsFile -Raw) -match 'language=en') "settings.ini still language=en after restart"

    Write-Host "=== Switch back to Bahasa Melayu ==="
    Select-Language $win 'Bahasa Melayu'
    $malay = Wait-Until { (Get-Name $win 'HeaderStatsText') -match 'kosong$' } 8000 'header stats switch back to Malay'
    Check $malay "header stats switched back to Malay"
    Check ((Get-SelectedLanguage $win) -eq 'Bahasa Melayu') "language selector shows Bahasa Melayu"
    Check ((Get-Content -LiteralPath $settingsFile -Raw) -match 'language=ms') "settings.ini stores language=ms"
    Check ((Get-Name $win 'Move_silverpalace') -eq 'Pindah') "Move button reads 'Pindah' again"
    Check ((Get-Name $win 'LibraryStatsText') -match 'daripada 8 game dipasang') "library stats back to Malay"
    $playMs = Wait-Until { (Get-ButtonText (Find-ById $win 'Play_genshin')) -match 'Buka HoYoPlay' } 8000 'Genshin primary back to Buka HoYoPlay'
    Check $playMs "Genshin primary reads 'Buka HoYoPlay' again"
    Check ((Get-ButtonText (Find-ById $win 'Launcher_genshin')) -match 'Main terus') "ghost button reads 'Main terus' again"
    Check ((Get-ButtonText (Find-ById $win 'Find_genshin')) -match 'Tukar lokasi') "find-folder button reads 'Tukar lokasi…' again"
    $texts = Get-AllTexts $win
    Check ($texts -contains 'Akses, main dan pindah game anime anda antara drive dengan selamat') "Malay subtitle restored"
    Check ($texts -contains 'Perpustakaan game') "Malay library title restored"
    Check ($texts -contains 'LOKASI' -and $texts -contains 'SAIZ') "Malay card labels restored"
    Check (-not ($texts -contains 'Game library')) "English library title gone"
}
catch {
    $script:fail++
    Write-Host "FAIL  exception: $($_.Exception.Message)"
    Write-Host $_.ScriptStackTrace
}
finally {
    Stop-App $app
    if ($null -eq $settingsBackup) {
        if (Test-Path -LiteralPath $settingsFile) { Remove-Item -LiteralPath $settingsFile -Force }
        if ((Test-Path -LiteralPath $settingsDir) -and -not (Get-ChildItem -LiteralPath $settingsDir -Force)) { Remove-Item -LiteralPath $settingsDir -Force }
    } else {
        [System.IO.File]::WriteAllText($settingsFile, $settingsBackup, (New-Object System.Text.UTF8Encoding $false))
    }
}
Write-Host "LANGUAGE RESULT: $($script:pass) passed, $($script:fail) failed"
if ($script:fail -gt 0) { exit 1 }
