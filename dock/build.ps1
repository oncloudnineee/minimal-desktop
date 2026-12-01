# Builds MinimalDock.exe with the C# compiler that ships with Windows (.NET Framework 4.8). No SDK needed.
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$fx   = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$out  = Join-Path $here 'app'
New-Item -ItemType Directory -Force -Path $out | Out-Null
& "$fx\csc.exe" /nologo /target:winexe /optimize+ /platform:anycpu `
    /out:"$out\MinimalDock.exe" `
    /r:"$fx\WPF\PresentationFramework.dll" /r:"$fx\WPF\PresentationCore.dll" /r:"$fx\WPF\WindowsBase.dll" /r:"$fx\System.Xaml.dll" `
    (Join-Path $here 'MinimalDock.cs')
if ($LASTEXITCODE -ne 0) { throw "build failed" }
"built $out\MinimalDock.exe"
