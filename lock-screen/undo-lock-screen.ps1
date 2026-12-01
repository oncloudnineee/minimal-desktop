# Puts back the lock screen you had before set-lock-screen.ps1 (picture + tips setting).
$ErrorActionPreference = 'Stop'
$here  = Split-Path -Parent $MyInvocation.MyCommand.Path
$saved = Join-Path $here 'previous-lock-screen'
$cdm   = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager'
if (-not (Test-Path "$saved\settings.json")) { throw "Nothing saved to undo (set-lock-screen.ps1 hasn't been run)." }
$state = Get-Content "$saved\settings.json" -Raw | ConvertFrom-Json

if ($state.picture) {
  Add-Type -AssemblyName System.Runtime.WindowsRuntime
  $null = [Windows.Storage.StorageFile, Windows.Storage, ContentType = WindowsRuntime]
  $null = [Windows.System.UserProfile.LockScreen, Windows.System.UserProfile, ContentType = WindowsRuntime]
  $ext = [System.WindowsRuntimeSystemExtensions].GetMethods()
  $opTask  = $ext | Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' } | Select-Object -First 1
  $actTask = $ext | Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncAction' } | Select-Object -First 1
  $t = $opTask.MakeGenericMethod([Windows.Storage.StorageFile]).Invoke($null, @([Windows.Storage.StorageFile]::GetFileFromPathAsync((Join-Path $saved $state.picture)))); $t.Wait()
  $a = $actTask.Invoke($null, @([Windows.System.UserProfile.LockScreen]::SetImageFileAsync($t.Result))); $a.Wait()
}
foreach ($name in 'RotatingLockScreenEnabled', 'RotatingLockScreenOverlayEnabled', 'SubscribedContent-338387Enabled') {
  if ($null -eq $state.$name) { Remove-ItemProperty $cdm -Name $name -ErrorAction SilentlyContinue }
  else { Set-ItemProperty $cdm -Name $name -Value ([int]$state.$name) -Type DWord }
}
"Previous lock screen restored."
