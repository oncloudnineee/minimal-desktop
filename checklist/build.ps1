# Builds TodayList.exe with the C# compiler that ships with Windows (.NET Framework 4.8). No SDK needed.
# Output: .\app\TodayList.exe  (put the Fonts folder next to it)
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$fx   = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$out  = Join-Path $here 'app'
New-Item -ItemType Directory -Force -Path $out | Out-Null
& "$fx\csc.exe" /nologo /target:winexe /optimize+ /platform:anycpu `
    /out:"$out\TodayList.exe" `
    /r:"$fx\WPF\PresentationFramework.dll" /r:"$fx\WPF\PresentationCore.dll" /r:"$fx\WPF\WindowsBase.dll" /r:"$fx\System.Xaml.dll" `
    (Join-Path $here 'TodayList.cs')
if ($LASTEXITCODE -ne 0) { throw "build failed" }
"built $out\TodayList.exe"
