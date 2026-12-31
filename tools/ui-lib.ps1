# Shared UI Automation / PrintWindow helpers for Anime Games Launcher UI tests.
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class AglUiCap {
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT r);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hwnd, IntPtr hdcBlt, uint nFlags);
}
"@

function Capture-Window([IntPtr]$h, [string]$path) {
    $r = New-Object AglUiCap+RECT
    [void][AglUiCap]::GetWindowRect($h, [ref]$r)
    $w = $r.Right - $r.Left; $hgt = $r.Bottom - $r.Top
    if ($w -le 0 -or $hgt -le 0) { return $false }
    $bmp = New-Object System.Drawing.Bitmap $w, $hgt
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $hdc = $g.GetHdc()
    $ok = [AglUiCap]::PrintWindow($h, $hdc, 2)
    $g.ReleaseHdc($hdc); $g.Dispose()
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    return $ok
}

function Find-ById($root, [string]$id) {
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty, $id)
    return $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
}

function Get-Name($root, [string]$id) {
    $el = Find-ById $root $id
    if ($el) { return $el.Current.Name } else { return "(missing)" }
}

function Get-ElementTexts($root) {
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
    $all = $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
    $list = @()
    foreach ($el in $all) { $list += $el.Current.Name }
    return $list
}

function Activate-Element($el) {
    if (-not $el) { throw "Element not found" }
    $obj = $null
    if ($el.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern, [ref]$obj)) { $obj.Invoke(); return "invoke" }
    if ($el.TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern, [ref]$obj)) { $obj.Select(); return "select" }
    if ($el.TryGetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern, [ref]$obj)) { $obj.Toggle(); return "toggle" }
    throw "No usable pattern on element " + $el.Current.Name
}

function Wait-Until([scriptblock]$Condition, [int]$TimeoutMs, [string]$Label) {
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    while ($sw.ElapsedMilliseconds -lt $TimeoutMs) {
        try { $r = & $Condition; if ($r) { return $true } } catch { }
        Start-Sleep -Milliseconds 250
    }
    Write-Host "TIMEOUT waiting for: $Label"
    return $false
}

function Remove-Junction([string]$path) {
    # rmdir (no /s) removes the junction itself and leaves the target untouched.
    if (-not (Test-Path -LiteralPath $path)) { return }
    & cmd.exe /c rmdir "`"$path`"" 2>$null | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "rmdir failed for $path ($LASTEXITCODE)" }
}

function Start-App([string]$exe) {
    $p = Start-Process -FilePath $exe -PassThru
    Start-Sleep -Milliseconds 1200
    $p.Refresh()
    if ($p.HasExited) { throw "App exited at start with code $($p.ExitCode)" }
    $winCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty, $p.Id)
    $win = $null
    for ($i = 0; $i -lt 40 -and -not $win; $i++) {
        $win = [System.Windows.Automation.AutomationElement]::RootElement.FindFirst([System.Windows.Automation.TreeScope]::Children, $winCond)
        if (-not $win) { Start-Sleep -Milliseconds 250 }
    }
    if (-not $win) { throw "Window not found for PID $($p.Id)" }
    $p.Refresh()
    return @{ Process = $p; Window = $win; Hwnd = $p.MainWindowHandle }
}
