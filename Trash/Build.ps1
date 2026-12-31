$ErrorActionPreference='Stop'
$framework="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$ico=Join-Path $PSScriptRoot '..\assets\icons-v2\trash.ico'
& "$framework\csc.exe" /nologo /target:winexe /platform:x64 /codepage:65001 /optimize+ /win32manifest:"$PSScriptRoot\Trash.manifest" /win32icon:"$ico" /reference:"$framework\WPF\PresentationFramework.dll" /reference:"$framework\WPF\PresentationCore.dll" /reference:"$framework\WPF\WindowsBase.dll" /reference:"$framework\System.Xaml.dll" /reference:"$framework\Microsoft.CSharp.dll" /reference:"$framework\Microsoft.VisualBasic.dll" /out:"$PSScriptRoot\WinDis.Trash.exe" "$PSScriptRoot\Trash.cs"
if($LASTEXITCODE -ne 0){throw 'Trash compilation failed'}
