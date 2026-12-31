# Non-destructive walkthrough of the real library and the Silver Palace move dialog.
# Nothing is moved here: the dialog is opened, target drives C: and D: are inspected, then closed.
param(
    [string]$Exe = (Join-Path $PSScriptRoot "..\tests\ui-build\AnimeGamesLauncher.exe"),
    [string]$OutDir = (Join-Path $PSScriptRoot "ui")
)
. (Join-Path $PSScriptRoot "ui-lib.ps1")
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

$app = Start-App $Exe
$p = $app.Process; $win = $app.Window; $hwnd = $app.Hwnd
try {
    # Wait until the library finished scanning sizes (Pindah for Silver Palace becomes enabled).
    $ok = Wait-Until { $b = Find-ById $win 'Move_silverpalace'; $b -and $b.Current.IsEnabled } 90000 'Silver Palace Pindah enabled'
    Write-Host "Library ready: $ok"
    Start-Sleep -Milliseconds 800
    Capture-Window $hwnd (Join-Path $OutDir 'library-real.png') | Out-Null

    foreach ($g in @('genshin','starrail','zzz','petitplanet','nte','wutheringwaves','silverpalace','endfield')) {
        $b = Find-ById $win ("Move_" + $g)
        $n = Get-Name $win ("Play_" + $g)
        Write-Host ("  card {0,-16} Pindah enabled={1}" -f $g, ($b -and $b.Current.IsEnabled))
    }

    $move = Find-ById $win 'Move_silverpalace'
    Write-Host "Activate Pindah for Silver Palace: $(Activate-Element $move)"
    $open = Wait-Until { $t = Find-ById $win 'MoveTitleText'; $t -and -not $t.Current.IsOffscreen -and $t.Current.Name -like '*Silver Palace*' } 15000 'move dialog open'
    Write-Host "Dialog open: $open"
    Start-Sleep -Milliseconds 700
    Write-Host "MoveSourceName    = $(Get-Name $win 'MoveSourceName')"
    Write-Host "MoveSourcePath    = $(Get-Name $win 'MoveSourcePath')"
    Write-Host "MoveSourceSize    = $(Get-Name $win 'MoveSourceSize')"

    foreach ($drive in @('C', 'D')) {
        $radio = Find-ById $win ("Target_" + $drive)
        if (-not $radio) { Write-Host "Target_$drive not found"; continue }
        Write-Host "Select target $drive : $(Activate-Element $radio)"
        Start-Sleep -Milliseconds 800
        Capture-Window $hwnd (Join-Path $OutDir ("dialog-silverpalace-" + $drive + ".png")) | Out-Null
        Write-Host "  --- target $drive ---"
        Write-Host "  MoveSpaceText     = $(Get-Name $win 'MoveSpaceText')"
        Write-Host "  MoveHintText      = $(Get-Name $win 'MoveHintText')"
        Write-Host "  MoveJunctionNote  = $(Get-Name $win 'MoveJunctionNote')"
        Write-Host "  PlanEstimateText  = $(Get-Name $win 'PlanEstimateText')"
        Write-Host "  MoveJunctionToggle enabled=$((Find-ById $win 'MoveJunctionToggle').Current.IsEnabled) state=$((Find-ById $win 'MoveJunctionToggle').GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState)"
        foreach ($g in @('genshin', 'starrail', 'zzz', 'petitplanet', 'nte', 'silverpalace', 'endfield')) {
            $ev = Find-ById $win ("Evict_" + $g)
            if ($ev) {
                Write-Host ("  evict option: {0}  enabled={1}" -f $g, $ev.Current.IsEnabled)
            }
        }
        $all = Get-ElementTexts $win
        foreach ($t in $all) {
            if ($t -match '^(Langkah |Buat ruang|Ruang di |Terdapat |Ruang tidak cukup|Cukup ruang|Tidak cukup|Pindah keluar)') { Write-Host "  text: $t" }
        }
    }

    $start = Find-ById $win 'StartMoveButton'
    Write-Host "Start enabled (preview only, will not click): $($start.Current.IsEnabled)"
    $closeBtn = Find-ById $win 'MoveCloseButton'
    if ($closeBtn) { Activate-Element $closeBtn | Out-Null }
    Start-Sleep -Milliseconds 600
    $t = Find-ById $win 'MoveTitleText'
    Write-Host "Dialog closed (title offscreen): $($t.Current.IsOffscreen)"
} finally {
    if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue }
}
Write-Host "DONE"
