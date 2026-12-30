# Opens the app, resizes its window and saves pictures, so layout changes can be checked by eye.
param([string]$Exe, [string]$Out, [string]$Prefix = "new", [switch]$Quick)
$ErrorActionPreference = "Stop"
New-Item -ItemType Directory -Force $Out | Out-Null
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class W {
  [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr h,int x,int y,int w,int t,bool r);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint f);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
}
"@
$p = Start-Process $Exe -PassThru
for ($i = 0; $i -lt 60; $i++) { Start-Sleep 1; $p.Refresh(); if ($p.HasExited) { throw "App exited with $($p.ExitCode)" }; if ($p.MainWindowHandle -ne 0) { break } }
Start-Sleep 12
$p.Refresh(); $h = $p.MainWindowHandle
Write-Host "Window: $($p.MainWindowTitle)"
$root = [Windows.Automation.AutomationElement]::FromHandle($h)
function Shot($name, $w, $t) {
  [W]::MoveWindow($h, 0, 0, $w, $t, $true) | Out-Null; Start-Sleep 2
  $b = New-Object Drawing.Bitmap $w, $t; $g = [Drawing.Graphics]::FromImage($b); $dc = $g.GetHdc()
  [W]::PrintWindow($h, $dc, 2) | Out-Null; $g.ReleaseHdc($dc); $b.Save("$Out/$Prefix-$name.png"); $g.Dispose(); $b.Dispose()
}
$left = New-Object Collections.Generic.SortedSet[string]
$script:bangla = 0
function Scan($page) {
  $types = [Windows.Automation.ControlType]::Text, [Windows.Automation.ControlType]::Button, [Windows.Automation.ControlType]::HeaderItem, [Windows.Automation.ControlType]::CheckBox, [Windows.Automation.ControlType]::RadioButton, [Windows.Automation.ControlType]::TabItem
  foreach ($t in $types) {
    $found = $root.FindAll("Descendants", (New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::ControlTypeProperty), $t))
    foreach ($el in $found) {
      $c = $el.Current
      if ($c.IsOffscreen) { continue }
      $text = $c.Name
      if ($text -match "[\u0980-\u09FF]") { $script:bangla++ }
      elseif ($text -match "[A-Za-z]{3}" -and $text -notmatch "[\\:]|DeepUninstaller\.") { [void]$left.Add("$page=$($text -replace '\s+', ' ')") }
    }
  }
}
function Find($id) {
  $root.FindFirst("Descendants", (New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::AutomationIdProperty), $id))
}
function Press($id) { (Find $id).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep 5 }
function Pick($id) { (Find $id).GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select(); Start-Sleep 5 }
try {
  Shot "start-1040" 1040 760
  if (-not $Quick) {
    Shot "menu-closed" 1040 760
    foreach ($g in "GrpClean","GrpUpdate","GrpPrivacy","GrpTools") { Press $g }
    Shot "menu-open" 1040 760
    $row = (Find "AppsGrid").FindFirst("Descendants", (New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::ControlTypeProperty), ([Windows.Automation.ControlType]::DataItem)))
    $row.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Shot "selected-1040" 1040 760
    Shot "small-900" 900 600
    Shot "wide-1440" 1440 900
    Shot "after-resize-1040" 1040 760
    Pick "TabWinApps"; Shot "winapps" 1040 760
    Pick "TabAll"; Shot "back-to-all" 1040 760
    foreach ($n in "NavHealth","NavJunk","NavAutoClean","NavInstaller","NavDoctor","NavStartup","NavExtensions","NavQuarantine","NavPrivacyGuard","NavDrivers","NavTracks","NavDebloat","NavWinget","NavStorage","NavLargeFiles","NavDuplicates","NavMonitor","NavUnlocker","NavShredder","NavRestorePoints","NavHostsEditor","NavContextMenu") { Press $n; Shot $n 1040 760; Scan $n }
    $all = ($left | Where-Object { $_ }) -join " | "
    Write-Host "::notice::Bangla texts seen: $($script:bangla); English left: $($left.Count)"
    for ($i = 0; $i -lt $all.Length -and $i -lt 24000; $i += 3000) { Write-Host "::notice::$($all.Substring($i, [Math]::Min(3000, $all.Length - $i)))" }
    # The app starts in Bangla. A few pages again in English, then back.
    $lang = Find "CmbLanguage"
    function Lang($i) {
      $lang.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand(); Start-Sleep 1
      $langs = $lang.FindAll("Descendants", (New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::ControlTypeProperty), ([Windows.Automation.ControlType]::ListItem)))
      if ($langs.Count -gt $i) { $langs[$i].GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select() }
      $lang.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse(); Start-Sleep 2
    }
    Lang 0
    foreach ($n in "NavPrograms","NavDrivers","NavHealth") { Press $n; Shot "$n-en" 1040 760 }
    Lang 1
    Press "NavAutoClean"; Press "BtnAutoCleanNow"; Start-Sleep 20; Shot "autoclean-ran-bn" 1040 760
    Press "NavPrograms"
    $combo = Find "CmbTheme"
    $combo.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand(); Start-Sleep 1
    $items = $combo.FindAll("Descendants", (New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::ControlTypeProperty), ([Windows.Automation.ControlType]::ListItem)))
    if ($items.Count -gt 1) { $items[1].GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select() }
    $combo.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse(); Start-Sleep 1
    Shot "white-1040" 1040 760
  }
} finally { if (-not $p.HasExited) { $p.Kill(); $p.WaitForExit() } }
