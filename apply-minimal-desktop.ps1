<#
  minimal desktop / apply
  -----------------------
  Dark monochrome wallpaper, dark mode, transparency, accent from wallpaper,
  hidden desktop icons, slim + auto-hidden taskbar.

  Run:   powershell -ExecutionPolicy Bypass -File .\apply-minimal-desktop.ps1
  Undo:  powershell -ExecutionPolicy Bypass -File .\undo-minimal-desktop.ps1

  Only touches your own user settings (HKCU). No admin needed.
  Your original settings are saved to Pictures\Wallpapers\Minimal\original-settings.json
  the first time this runs, and undo restores them from there.
#>
$ErrorActionPreference = 'Stop'

$src  = Split-Path -Parent $MyInvocation.MyCommand.Path
$dest = Join-Path ([Environment]::GetFolderPath('MyPictures')) 'Wallpapers\Minimal'
New-Item -ItemType Directory -Force -Path $dest | Out-Null

function Say($text, $color = 'Gray') { Write-Host "  $text" -ForegroundColor $color }

Write-Host ''
Say 'minimal desktop' White
Say '---------------' DarkGray

# ---------------------------------------------------------------- files
# Copy everything somewhere permanent so the wallpaper and undo script survive.
foreach ($f in 'wallpaper-dark-mono.png', 'MinimalClock-Lively.zip', 'apply-minimal-desktop.ps1', 'undo-minimal-desktop.ps1') {
    $from = Join-Path $src $f
    $to   = Join-Path $dest $f
    if ((Test-Path $from) -and ($from -ne $to)) { Copy-Item $from $to -Force }
}
$wall = Join-Path $dest 'wallpaper-dark-mono.png'
if (-not (Test-Path $wall)) { throw "Wallpaper not found next to this script: wallpaper-dark-mono.png" }
Say "files copied to $dest"

# ---------------------------------------------------------------- backup
$P_DESK  = 'HKCU:\Control Panel\Desktop'
$P_PERS  = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize'
$P_DWM   = 'HKCU:\Software\Microsoft\Windows\DWM'
$P_ADV   = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced'
$P_SRCH  = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Search'
$P_STUCK = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StuckRects3'

$targets = @(
    @($P_DESK, 'WallPaper'), @($P_DESK, 'WallpaperStyle'), @($P_DESK, 'TileWallpaper'), @($P_DESK, 'AutoColorization'),
    @($P_PERS, 'AppsUseLightTheme'), @($P_PERS, 'SystemUsesLightTheme'), @($P_PERS, 'EnableTransparency'), @($P_PERS, 'ColorPrevalence'),
    @($P_DWM, 'ColorPrevalence'),
    @($P_ADV, 'HideIcons'), @($P_ADV, 'ShowTaskViewButton'), @($P_ADV, 'TaskbarDa'), @($P_ADV, 'TaskbarAl'),
    @($P_SRCH, 'SearchboxTaskbarMode'),
    @($P_STUCK, 'Settings')
)

$backup = Join-Path $dest 'original-settings.json'
if (Test-Path $backup) {
    Say 'original settings already backed up (kept as-is)' DarkGray
} else {
    $rows = foreach ($t in $targets) {
        $row = [ordered]@{ Path = $t[0]; Name = $t[1]; Exists = $false; Kind = $null; Value = $null }
        if (Test-Path $t[0]) {
            $key = Get-Item $t[0]
            if ($key.GetValueNames() -contains $t[1]) {
                $v = $key.GetValue($t[1], $null, 'DoNotExpandEnvironmentNames')
                $row.Exists = $true
                $row.Kind   = $key.GetValueKind($t[1]).ToString()
                $row.Value  = if ($v -is [byte[]]) { [Convert]::ToBase64String($v) } else { $v }
            }
        }
        [pscustomobject]$row
    }
    $rows | ConvertTo-Json | Set-Content -Path $backup -Encoding UTF8
    Say "original settings backed up"
}

# ---------------------------------------------------------------- helpers
function Set-Reg($path, $name, $value, $type = 'DWord') {
    try {
        if (-not (Test-Path $path)) { New-Item -Path $path -Force | Out-Null }
        New-ItemProperty -Path $path -Name $name -Value $value -PropertyType $type -Force | Out-Null
        return $true
    } catch {
        Say "(skipped $($name): Windows won't let scripts change it)" DarkGray
        return $false
    }
}
function Get-Reg($path, $name) {
    try { (Get-ItemProperty -Path $path -Name $name -ErrorAction Stop).$name } catch { $null }
}

# ---------------------------------------------------------------- wallpaper
Set-Reg $P_DESK 'WallpaperStyle' '10' 'String' | Out-Null   # Fill
Set-Reg $P_DESK 'TileWallpaper'  '0'  'String' | Out-Null
Set-Reg $P_DESK 'AutoColorization' 1 | Out-Null             # accent colour picked from wallpaper

if (-not ('MinimalDesktop.Native' -as [type])) {
    Add-Type -Namespace MinimalDesktop -Name Native -MemberDefinition @'
[DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
public static extern bool SystemParametersInfo(int uAction, int uParam, string lpvParam, int fuWinIni);
'@
}
[MinimalDesktop.Native]::SystemParametersInfo(20, 0, $wall, 3) | Out-Null   # SPI_SETDESKWALLPAPER, save + broadcast
Say 'wallpaper set (dark monochrome)'

# ---------------------------------------------------------------- theme
Set-Reg $P_PERS 'AppsUseLightTheme'    0 | Out-Null
Set-Reg $P_PERS 'SystemUsesLightTheme' 0 | Out-Null
Set-Reg $P_PERS 'EnableTransparency'   1 | Out-Null
Set-Reg $P_PERS 'ColorPrevalence'      0 | Out-Null   # no accent colour on Start / taskbar
Set-Reg $P_DWM  'ColorPrevalence'      0 | Out-Null   # no accent colour on title bars
Say 'dark mode + transparency on, accent kept off surfaces'

# ---------------------------------------------------------------- desktop + taskbar
Set-Reg $P_ADV 'HideIcons' 1 | Out-Null
Say 'desktop icons hidden (right-click desktop > View > Show desktop icons to bring back)'

Set-Reg $P_ADV 'ShowTaskViewButton' 0 | Out-Null
Set-Reg $P_ADV 'TaskbarAl' 1 | Out-Null                       # centered
if ((Get-Reg $P_ADV 'TaskbarDa') -ne 0) { Set-Reg $P_ADV 'TaskbarDa' 0 | Out-Null }   # Widgets
$search = Get-Reg $P_SRCH 'SearchboxTaskbarMode'
if ($search -in 2, 3) { Set-Reg $P_SRCH 'SearchboxTaskbarMode' 1 | Out-Null }       # box -> icon (leaves "hidden" alone)
Say 'taskbar slimmed (no Task View / Widgets, search not a big box)'

$stuck = Get-Reg $P_STUCK 'Settings'
if ($stuck -is [byte[]] -and $stuck.Length -gt 8) {
    if ($stuck[8] -ne 3) { $stuck[8] = 3; Set-Reg $P_STUCK 'Settings' $stuck 'Binary' | Out-Null }
    Say 'taskbar auto-hide on'
}

# ---------------------------------------------------------------- refresh
Say 'restarting Explorer to apply (open File Explorer windows will close)...' DarkGray
Stop-Process -Name explorer -Force -ErrorAction SilentlyContinue
Start-Sleep -Seconds 2
if (-not (Get-Process explorer -ErrorAction SilentlyContinue)) { Start-Process explorer.exe }

Write-Host ''
Say 'done.' White
Write-Host ''
Say 'live clock wallpaper (optional, recommended):' White
Say '  1. install Lively Wallpaper once:   winget install --id rocksdanister.LivelyWallpaper -e'
Say '     (or search "Lively Wallpaper" in the Microsoft Store)'
Say "  2. in Lively click  +  (Add wallpaper) and pick:"
Say "     $(Join-Path $dest 'MinimalClock-Lively.zip')"
Say '  3. right-click it > Customise  to change name, 12/24h, font style, grain, seconds'
Write-Host ''
Say 'undo everything:' White
Say "  powershell -ExecutionPolicy Bypass -File `"$(Join-Path $dest 'undo-minimal-desktop.ps1')`""
Write-Host ''
