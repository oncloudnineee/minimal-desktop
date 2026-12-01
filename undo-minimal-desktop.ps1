<#
  minimal desktop / undo
  ----------------------
  Restores every setting apply-minimal-desktop.ps1 changed, using the backup it
  saved to Pictures\Wallpapers\Minimal\original-settings.json.

  Run:  powershell -ExecutionPolicy Bypass -File .\undo-minimal-desktop.ps1
  (Lively Wallpaper, if you installed it, is separate: close it or uninstall it normally.)
#>
$ErrorActionPreference = 'Stop'

function Say($text, $color = 'Gray') { Write-Host "  $text" -ForegroundColor $color }

$backup = Join-Path ([Environment]::GetFolderPath('MyPictures')) 'Wallpapers\Minimal\original-settings.json'
if (-not (Test-Path $backup)) {
    $backup = Join-Path (Split-Path -Parent $MyInvocation.MyCommand.Path) 'original-settings.json'
}
if (-not (Test-Path $backup)) {
    Say 'No backup found (original-settings.json). Nothing to undo.' Yellow
    exit 1
}

Write-Host ''
Say 'minimal desktop / undo' White
Say '----------------------' DarkGray

$rows = Get-Content -Path $backup -Raw | ConvertFrom-Json
foreach ($r in $rows) {
    try {
        if ($r.Exists) {
            if (-not (Test-Path $r.Path)) { New-Item -Path $r.Path -Force | Out-Null }
            $val = switch ($r.Kind) {
                'Binary' { , [Convert]::FromBase64String([string]$r.Value) }
                'DWord'  { [int]$r.Value }
                'QWord'  { [long]$r.Value }
                default  { [string]$r.Value }
            }
            New-ItemProperty -Path $r.Path -Name $r.Name -Value $val -PropertyType $r.Kind -Force | Out-Null
        } elseif (Test-Path $r.Path) {
            Remove-ItemProperty -Path $r.Path -Name $r.Name -ErrorAction SilentlyContinue
        }
    } catch {
        Say "(couldn't restore $($r.Name))" DarkGray
    }
}
Say 'settings restored'

# Re-apply the original wallpaper so it shows immediately.
$orig = ($rows | Where-Object { $_.Name -eq 'WallPaper' } | Select-Object -First 1).Value
if (-not ('MinimalDesktop.Native' -as [type])) {
    Add-Type -Namespace MinimalDesktop -Name Native -MemberDefinition @'
[DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
public static extern bool SystemParametersInfo(int uAction, int uParam, string lpvParam, int fuWinIni);
'@
}
[MinimalDesktop.Native]::SystemParametersInfo(20, 0, [string]$orig, 3) | Out-Null
Say 'original wallpaper back'

Say 'restarting Explorer to apply (open File Explorer windows will close)...' DarkGray
Stop-Process -Name explorer -Force -ErrorAction SilentlyContinue
Start-Sleep -Seconds 2
if (-not (Get-Process explorer -ErrorAction SilentlyContinue)) { Start-Process explorer.exe }

Write-Host ''
Say 'done. Your desktop is back to how it was.' White
Write-Host ''
