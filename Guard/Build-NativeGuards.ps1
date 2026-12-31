param([string]$Zig)
$ErrorActionPreference='Stop'
if($Zig){
    # Optional portable compiler, supplied explicitly. No installer or registry changes.
    foreach($kind in 0,1){
        $dest=if($kind){Join-Path $PSScriptRoot '..\Desktop\Icons\WinDis.DesktopGuard.exe'}else{Join-Path $PSScriptRoot 'WinDis.TaskbarGuard.exe'}
        & $Zig c++ -std=c++17 -O2 -g0 -DNDEBUG "-DDESKTOP_GUARD=$kind" -target x86_64-windows-gnu -municode '-Wl,--subsystem,windows' "$PSScriptRoot\GuardNative.cpp" -luser32 -lshell32 -ladvapi32 -o $dest
        if($LASTEXITCODE){throw "Native guard compilation failed ($kind)"}
    }
    return
}
$vswhere=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
$install=& $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if(!$install){throw 'Visual Studio C++ Build Tools missing'}
$vc=(Get-ChildItem (Join-Path $install 'VC\Tools\MSVC') -Directory | Sort-Object Name -Descending | Select-Object -First 1).FullName
$sdk=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Windows Kits\10'
$ver=(Get-ChildItem (Join-Path $sdk 'Include') -Directory | Where-Object {Test-Path (Join-Path $_.FullName 'um\windows.h')} | Sort-Object Name -Descending | Select-Object -First 1).Name
$env:INCLUDE="$vc\include;$sdk\Include\$ver\ucrt;$sdk\Include\$ver\shared;$sdk\Include\$ver\um"
$env:LIB="$vc\lib\x64;$sdk\Lib\$ver\ucrt\x64;$sdk\Lib\$ver\um\x64"
$env:PATH="$vc\bin\Hostx64\x64;$env:PATH"
$cl="$vc\bin\Hostx64\x64\cl.exe"
$qa=Join-Path $PSScriptRoot 'NativeQA'
New-Item -ItemType Directory -Force $qa|Out-Null
& $cl /nologo /std:c++17 /O2 /MT /EHsc /utf-8 /D DESKTOP_GUARD=0 /Fo:"$qa\taskbar.obj" /Fe:"$PSScriptRoot\WinDis.TaskbarGuard.exe" "$PSScriptRoot\GuardNative.cpp" /link /SUBSYSTEM:WINDOWS user32.lib shell32.lib advapi32.lib
if($LASTEXITCODE){throw 'TaskbarGuard build failed'}
$desktop=Join-Path $PSScriptRoot '..\Desktop\Icons\WinDis.DesktopGuard.exe'
& $cl /nologo /std:c++17 /O2 /MT /EHsc /utf-8 /D DESKTOP_GUARD=1 /Fo:"$qa\desktop.obj" /Fe:"$desktop" "$PSScriptRoot\GuardNative.cpp" /link /SUBSYSTEM:WINDOWS user32.lib shell32.lib advapi32.lib
if($LASTEXITCODE){throw 'DesktopGuard build failed'}
