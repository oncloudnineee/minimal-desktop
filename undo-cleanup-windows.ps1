<#
  minimal desktop / undo Windows cleanup
  Restores every value cleanup-windows.ps1 changed (Start menu, nags, sounds) from
  cleanup-original-settings.json. The lock screen picture is changed back in Settings.
#>
$ErrorActionPreference = 'Stop'
$dir = Join-Path ([Environment]::GetFolderPath('MyPictures')) 'Wallpapers\Minimal'
$backup = Join-Path $dir 'cleanup-original-settings.json'
function Say($text, $color = 'Gray') { Write-Host "  $text" -ForegroundColor $color }
if (-not (Test-Path $backup)) { Say 'No backup found (cleanup-original-settings.json). Nothing to undo.' Yellow; exit 1 }

$HKCU = [Microsoft.Win32.Registry]::CurrentUser
Write-Host ''
Say 'minimal desktop / undo windows cleanup' White
$rows = Get-Content $backup -Raw | ConvertFrom-Json
$n = 0
foreach ($r in $rows) {
    try {
        if ($r.Exists) {
            $k = $HKCU.CreateSubKey($r.Key)
            $val = switch ($r.Kind) { 'DWord' { [int]$r.Value } 'QWord' { [long]$r.Value } default { [string]$r.Value } }
            $k.SetValue([string]$r.Name, $val, [Microsoft.Win32.RegistryValueKind]$r.Kind)
            $k.Close()
        } else {
            $k = $HKCU.OpenSubKey($r.Key, $true)
            if ($k) { $k.DeleteValue([string]$r.Name, $false); $k.Close() }
        }
        $n++
    } catch { Say "(couldn't restore $($r.Key)\$($r.Name))" DarkGray }
}
Say "restored $n values (Start menu, tips, sounds)"
Get-Process StartMenuExperienceHost -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Say 'lock screen: opening Settings so you can pick your old picture' Yellow
Start-Process 'ms-settings:lockscreen'
Write-Host ''
Say 'done.' White
Write-Host ''
