param([ValidateSet('All','Desktop','Icons','Finder','ControlCenter','Dock','Launchpad','Launcher')]$Component='All',[switch]$Stage)
$ErrorActionPreference='Stop'
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$refs=@('WPF\PresentationFramework','WPF\PresentationCore','WPF\WindowsBase','WPF\UIAutomationProvider','WPF\UIAutomationTypes','System.Xaml','System.Management','Microsoft.CSharp','Microsoft.VisualBasic','System.Windows.Forms','System.Drawing')|ForEach-Object{"/r:$fx\$_.dll"}
$errors=@()
Push-Location (Split-Path $PSScriptRoot -Parent)
try{
 $suffix=if($Stage){'.v5'}else{''}
 $targets=[ordered]@{
    Icons=@('Desktop\Icons\WinDisDesktopIcons','Desktop\Icons\DesktopIconsPrimary.cs')
    Desktop=@('Desktop\WinDisTopBar','Desktop\TopBar.cs','Desktop\MenuBar.cs')
    Finder=@('Finder\WinDisFinder','Finder\WinDisFinder.cs','Finder\FileOps.cs','/win32manifest:Finder\WinDisFinder.manifest','/win32icon:assets\icons-v2\finder.ico')
    Dock=@('Dock\WinDis.Dock','Dock\Dock.cs','/win32manifest:Dock\Dock.manifest')
    Launchpad=@('Launchpad\WinDis.Launchpad','Launchpad\Launchpad.cs','/win32manifest:Launchpad\Launchpad.manifest')
    ControlCenter=@('ControlCenter\WinDis.ControlCenter','ControlCenter\Primary.cs','/win32manifest:ControlCenter\app.manifest')
    Launcher=@('WinDis','Shared\Launcher.cs')
 }
 foreach($entry in $targets.GetEnumerator()){
    if($Component -ne 'All' -and $Component -ne $entry.Key){continue}
    $out=$entry.Value[0]+$suffix+'.exe'
    $opts=@($entry.Value|Select-Object -Skip 1)
    if($entry.Key -in 'Dock','Launchpad'){$opts+='Shared\AppArtwork.cs'}
    if($entry.Key -ne 'Launcher'){$opts+='Shared\Glass.cs'}
    if($entry.Key -ne 'Finder'){$opts+='/win32icon:assets\brand\WinDis.ico'}
    & "$fx\csc.exe" /nologo /target:winexe /platform:x64 /codepage:65001 /optimize+ "/out:$out" @refs @opts
    if($LASTEXITCODE -ne 0){$errors+=$out}else{"Built $out"}
 }
 if($errors.Count){throw "Build failed $errors"}
}finally{Pop-Location}
if($Component -eq 'All' -and !$Stage){
 $root=Split-Path $PSScriptRoot -Parent
 & (Join-Path $root 'Keys\build.ps1')
 & (Join-Path $root 'Trash\Build.ps1')
 & (Join-Path $root 'Guard\Build-NativeGuards.ps1')
 & (Join-Path $root 'Activate-WinDis.ps1') -CheckOnly
}
