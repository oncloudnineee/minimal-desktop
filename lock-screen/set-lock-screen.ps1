# Sets the lock screen to the Minimal art (lock.jpg, next to this script) and turns off the
# tips / fun facts Windows draws over it. Same as picking a picture in Settings > Personalization >
# Lock screen, so you can change it there any time. undo-lock-screen.ps1 puts back what you had.
# -DryRun checks everything without changing anything.
param([switch]$DryRun)
$ErrorActionPreference = 'Stop'
$here  = Split-Path -Parent $MyInvocation.MyCommand.Path
$img   = Join-Path $here 'lock.jpg'
$saved = Join-Path $here 'previous-lock-screen'
$cdm   = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager'

Add-Type -AssemblyName System.Runtime.WindowsRuntime
$null = [Windows.Storage.StorageFile, Windows.Storage, ContentType = WindowsRuntime]
$null = [Windows.System.UserProfile.LockScreen, Windows.System.UserProfile, ContentType = WindowsRuntime]
$ext = [System.WindowsRuntimeSystemExtensions].GetMethods()
$opTask  = $ext | Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' } | Select-Object -First 1
$actTask = $ext | Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncAction' } | Select-Object -First 1
function Wait-Result($op, [Type]$type) { $t = $opTask.MakeGenericMethod($type).Invoke($null, @($op)); $t.Wait(); $t.Result }
function Wait-Done($op) { $t = $actTask.Invoke($null, @($op)); $t.Wait() }

if (-not (Test-Path $img)) { throw "lock.jpg not found next to this script" }
$file = Wait-Result ([Windows.Storage.StorageFile]::GetFileFromPathAsync($img)) ([Windows.Storage.StorageFile])

# remember what you have now (only the first time, so running this twice can't overwrite it)
if (-not (Test-Path "$saved\settings.json")) {
  $now = Get-ItemProperty $cdm -ErrorAction SilentlyContinue
  $state = [ordered]@{
    picture = ''
    RotatingLockScreenEnabled        = $now.RotatingLockScreenEnabled
    RotatingLockScreenOverlayEnabled = $now.RotatingLockScreenOverlayEnabled
    'SubscribedContent-338387Enabled' = $now.'SubscribedContent-338387Enabled'
  }
  # copy the picture Windows is showing now (its own copy, so it works even if the original file is gone)
  $stream = [Windows.System.UserProfile.LockScreen]::GetImageStream()
  if ($stream -and $stream.Size -gt 0) {
    $src = [System.IO.WindowsRuntimeStreamExtensions]::AsStreamForRead($stream)
    $ms = New-Object IO.MemoryStream; $src.CopyTo($ms); $src.Dispose(); $stream.Dispose()
    $bytes = $ms.ToArray()
    $state.picture = 'previous' + $(if ($bytes[0] -eq 0x89) { '.png' } else { '.jpg' })
    if (-not $DryRun) { New-Item -ItemType Directory -Force $saved | Out-Null; [IO.File]::WriteAllBytes((Join-Path $saved $state.picture), $bytes) }
    "saved your current lock screen picture ({0:N1} MB)" -f ($bytes.Length / 1MB)
  } else { "your current lock screen is Windows' default / Spotlight" }
  if (-not $DryRun) { $state | ConvertTo-Json | Set-Content "$saved\settings.json" -Encoding utf8 }
}

if ($DryRun) { "dry run OK: found $($file.Name), lock-screen API ready. Nothing changed."; return }
Wait-Done ([Windows.System.UserProfile.LockScreen]::SetImageFileAsync($file))
Set-ItemProperty $cdm -Name RotatingLockScreenEnabled -Value 0 -Type DWord          # a picture, not Spotlight
Set-ItemProperty $cdm -Name RotatingLockScreenOverlayEnabled -Value 0 -Type DWord   # no tips / fun facts on top
Set-ItemProperty $cdm -Name 'SubscribedContent-338387Enabled' -Value 0 -Type DWord
"Lock screen set. Press Win+L to see it."
