$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$qa=Join-Path $root 'QA\v51'
[void][IO.Directory]::CreateDirectory($qa)
$exe=Join-Path $qa 'Night.exe'
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
& "$fx\csc.exe" /nologo /target:exe /platform:x64 /optimize+ "/out:$exe" "/r:$fx\System.Drawing.dll" "$PSScriptRoot\Night.cs"
if($LASTEXITCODE){throw 'Wallpaper compilation failed'}
& $exe (Join-Path $root 'Desktop\WinDis-Night.png') (Join-Path $qa 'Night.png')
if($LASTEXITCODE){throw 'Wallpaper render failed'}
