$ErrorActionPreference='Stop'

$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
& "$fx\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /out:"$PSScriptRoot\WinDis.Keys.exe" /reference:System.Windows.Forms.dll "$PSScriptRoot\Program.cs"
if($LASTEXITCODE -ne 0){throw "Compiler exit $LASTEXITCODE"}
