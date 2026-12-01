<#
  minimal desktop / Windows cleanup
  ---------------------------------
  - Start menu: no Recommended files/apps, no tips, no account nags, more room for pins
  - No "tips and suggestions" / welcome-experience nags
  - Silent system sounds (the "No Sounds" scheme)
  - Lock screen: your crowned wallpaper, without the "fun facts" overlay

  Run:   powershell -ExecutionPolicy Bypass -File "<this file>"
  Undo:  powershell -ExecutionPolicy Bypass -File "<folder>\undo-cleanup-windows.ps1"

  Only touches your own user settings (HKCU). No admin needed.
  Original values are saved to cleanup-original-settings.json (first run only).
#>
$ErrorActionPreference = 'Stop'
$dir = Join-Path ([Environment]::GetFolderPath('MyPictures')) 'Wallpapers\Minimal'
New-Item -ItemType Directory -Force -Path $dir | Out-Null
$backup = Join-Path $dir 'cleanup-original-settings.json'
$lockImage = Join-Path $dir 'wallpaper-engine\upscaled-4k.png'

function Say($text, $color = 'Gray') { Write-Host "  $text" -ForegroundColor $color }
$HKCU = [Microsoft.Win32.Registry]::CurrentUser

Write-Host ''
Say 'minimal desktop / windows cleanup' White
Say '---------------------------------' DarkGray

# ------------------------------------------------------------------ what we change
$ADV = 'Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced'
$CDM = 'Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager'
$UPE = 'Software\Microsoft\Windows\CurrentVersion\UserProfileEngagement'

$dwords = @(
    @($ADV, 'Start_IrisRecommendations', 0),   # Start: recommendations for tips, shortcuts, new apps
    @($ADV, 'Start_TrackDocs', 0),             # Start: recommended/recent files
    @($ADV, 'Start_TrackProgs', 0),            # Start: most used apps
    @($ADV, 'Start_AccountNotifications', 0),  # Start: account-related notifications
    @($ADV, 'Start_Layout', 1),                # Start: "More pins" layout
    @($CDM, 'SubscribedContent-338389Enabled', 0),  # tips and suggestions when using Windows
    @($CDM, 'SubscribedContent-310093Enabled', 0),  # Windows welcome experience after updates
    @($CDM, 'SubscribedContent-338388Enabled', 0),  # suggestions in Start
    @($CDM, 'SystemPaneSuggestionsEnabled', 0),
    @($CDM, 'RotatingLockScreenOverlayEnabled', 0), # lock screen fun facts / tips
    @($CDM, 'SubscribedContent-338387Enabled', 0),
    @($UPE, 'ScoobeSystemSettingEnabled', 0)        # "finish setting up your device" nag
)

# Sound events: every Schemes\Apps\<app>\<event>\.Current default value, plus the scheme name.
$sounds = @(@('AppEvents\Schemes', ''))
$apps = $HKCU.OpenSubKey('AppEvents\Schemes\Apps')
if ($apps) {
    foreach ($a in $apps.GetSubKeyNames()) {
        $ak = $apps.OpenSubKey($a)
        foreach ($e in $ak.GetSubKeyNames()) {
            $cur = "AppEvents\Schemes\Apps\$a\$e\.Current"
            if ($HKCU.OpenSubKey($cur)) { $sounds += ,@($cur, '') }
        }
        $ak.Close()
    }
    $apps.Close()
}

# ------------------------------------------------------------------ backup (first run only)
function Read-Value($sub, $name) {
    $row = [ordered]@{ Key = $sub; Name = $name; Exists = $false; Kind = $null; Value = $null }
    $k = $HKCU.OpenSubKey($sub)
    if ($k) {
        if ($k.GetValueNames() -contains $name) {
            $row.Exists = $true
            $row.Kind = $k.GetValueKind($name).ToString()
            $row.Value = $k.GetValue($name, $null, 'DoNotExpandEnvironmentNames')
        }
        $k.Close()
    }
    [pscustomobject]$row
}

if (Test-Path $backup) {
    Say 'original settings already backed up (kept as-is)' DarkGray
} else {
    $rows = @()
    foreach ($d in $dwords) { $rows += Read-Value $d[0] $d[1] }
    foreach ($s in $sounds) { $rows += Read-Value $s[0] $s[1] }
    $rows | ConvertTo-Json | Set-Content -Path $backup -Encoding UTF8
    Say "original settings backed up ($($rows.Count) values)"
}

function Write-Value($sub, $name, $value, $kind) {
    try {
        $k = $HKCU.CreateSubKey($sub)
        $k.SetValue($name, $value, [Microsoft.Win32.RegistryValueKind]$kind)
        $k.Close()
    } catch { Say "(skipped $sub\$name)" DarkGray }
}

# ------------------------------------------------------------------ start menu + nags
foreach ($d in $dwords) { Write-Value $d[0] $d[1] ([int]$d[2]) 'DWord' }
Say 'Start menu: recommendations, recent files and tips off; more pins'
Say 'tips / welcome / "finish setup" nags off'

# ------------------------------------------------------------------ silent sounds
Write-Value 'AppEvents\Schemes' '' '.None' 'String'
$silenced = 0
for ($i = 1; $i -lt $sounds.Count; $i++) {
    $s = $sounds[$i]
    $k = $HKCU.OpenSubKey($s[0])
    $kind = if ($k -and ($k.GetValueNames() -contains '')) { $k.GetValueKind('').ToString() } else { 'String' }
    if ($k) { $k.Close() }
    Write-Value $s[0] '' '' $kind
    $silenced++
}
Say "system sounds silenced ($silenced events)"

# ------------------------------------------------------------------ lock screen
$lockDone = $false
if (Test-Path $lockImage) {
    try {
        Add-Type -AssemblyName System.Runtime.WindowsRuntime
        $ext = [System.WindowsRuntimeSystemExtensions].GetMethods()
        $asTaskOp = $ext | Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' } | Select-Object -First 1
        $asTaskAct = $ext | Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncAction' } | Select-Object -First 1
        [void][Windows.Storage.StorageFile,Windows.Storage,ContentType=WindowsRuntime]
        [void][Windows.System.UserProfile.LockScreen,Windows.System.UserProfile,ContentType=WindowsRuntime]
        $t = $asTaskOp.MakeGenericMethod([Windows.Storage.StorageFile]).Invoke($null, @([Windows.Storage.StorageFile]::GetFileFromPathAsync($lockImage)))
        [void]$t.Wait(-1)
        $t2 = $asTaskAct.Invoke($null, @([Windows.System.UserProfile.LockScreen]::SetImageFileAsync($t.Result)))
        [void]$t2.Wait(-1)
        $lockDone = $true
        Say 'lock screen set to your wallpaper'
    } catch {
        Say "(couldn't set the lock screen automatically: $($_.Exception.InnerException.Message))" DarkGray
    }
}
if (-not $lockDone) {
    Say 'lock screen: opening Settings. Pick "Picture" > Browse photos >' Yellow
    Say "  $lockImage" Yellow
    Start-Process 'ms-settings:lockscreen'
}

# ------------------------------------------------------------------ refresh Start
Get-Process StartMenuExperienceHost -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Say 'Start menu refreshed'

Write-Host ''
Say 'done.' White
Say "undo:  powershell -ExecutionPolicy Bypass -File `"$(Join-Path $dir 'undo-cleanup-windows.ps1')`""
Write-Host ''
