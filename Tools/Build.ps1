param([ValidateSet('All','Removal','Desktop','Icons','Finder','ControlCenter','Dock','Launchpad','Launcher','Keys')]$Component='All',[switch]$Stage,[string]$Zig)
$ErrorActionPreference='Stop'
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$refs=@('WPF\PresentationFramework','WPF\PresentationCore','WPF\WindowsBase','WPF\UIAutomationProvider','WPF\UIAutomationTypes','System.Xaml','System.Management','Microsoft.CSharp','Microsoft.VisualBasic','System.Windows.Forms','System.Drawing')|ForEach-Object{"/r:$fx\$_.dll"}
$meta=Join-Path $env:WINDIR 'System32\WinMetadata'
$packageRefs=@("/r:$fx\System.Runtime.WindowsRuntime.dll","/r:$fx\System.Runtime.dll","/r:$fx\System.Runtime.InteropServices.WindowsRuntime.dll","/r:$fx\System.Threading.Tasks.dll","/r:$meta\Windows.Management.winmd","/r:$meta\Windows.ApplicationModel.winmd","/r:$meta\Windows.Foundation.winmd")
$errors=@()
Push-Location (Split-Path $PSScriptRoot -Parent)
try{
 $suffix=if($Stage){'.v5'}else{''}
 $targets=[ordered]@{
    Keys=@('Keys\WinDis.Keys','Keys\Program.cs')
    Icons=@('Desktop\Icons\WinDisDesktopIcons','Desktop\Icons\DesktopIconsPrimary.cs','Desktop\Icons\DesktopSelection.cs','Desktop\Icons\WidgetBoard.cs','Desktop\Icons\WidgetLayout.cs','Desktop\Icons\WidgetActions.cs','Desktop\Icons\WidgetReminders.cs','Desktop\Icons\WidgetFaces.cs','Desktop\Icons\WidgetPhotos.cs','Desktop\Icons\WidgetApps.cs','Desktop\Icons\ApplicationWindows.cs','Desktop\Icons\WidgetActivity.cs','Desktop\Icons\WidgetBrowserMedia.cs','Desktop\Icons\WidgetCompose.cs','Desktop\Icons\WidgetChannels.cs','Desktop\Icons\WidgetTimeline.cs','Desktop\Icons\WidgetShortcuts.cs','Desktop\Icons\WidgetMixer.cs','ControlCenter\AppAudio.cs','Desktop\Icons\WidgetTests.cs','Desktop\Icons\WidgetSources.cs','Desktop\Icons\WidgetGallery.cs','Desktop\Icons\WidgetHost.cs','Desktop\Icons\DesktopStacks.cs')
    Removal=@('Trash\WinDis.Remove','Desktop\Icons\AppRemoval.cs','Trash\RemovalHost.cs','Trash\RegistryRemains.cs','Finder\FileOps.cs','/win32manifest:Trash\Trash.manifest')
    Desktop=@('Desktop\WinDisTopBar','Desktop\TopBar.cs','Desktop\MenuBar.cs','/win32manifest:Desktop\WinDisTopBar.manifest')
    Finder=@('Finder\WinDisFinder','Finder\WinDisFinder.cs','Finder\QuickLook.cs','Finder\Inspector.cs','/resource:ControlCenter\TrayScrollbar.xaml,Finder.Scrollbar','Finder\Tags.cs','Finder\Tabs.cs','Finder\Appearance.cs','Finder\Names.cs','Finder\FileOps.cs','/win32manifest:Finder\WinDisFinder.manifest','/win32icon:assets\icons-v2\finder.ico')
    Dock=@('Dock\WinDis.Dock','Dock\Dock.cs','Dock\Magnification.cs','Dock\Corners.cs','Dock\Preferences.cs','Shared\DockPreferences.cs','/win32manifest:Dock\Dock.manifest')
    Launchpad=@('Launchpad\WinDis.Launchpad','Launchpad\Launchpad.cs','Launchpad\QuickSearch.cs','Launchpad\Pages.cs','Launchpad\Spotlight.cs','Launchpad\Overview.cs','/win32manifest:Launchpad\Launchpad.manifest')
    ControlCenter=@('ControlCenter\WinDis.ControlCenter','ControlCenter\Primary.cs','ControlCenter\AppAudio.cs','ControlCenter\MixerView.cs','Shared\DockPreferences.cs','ControlCenter\ShellSettings.cs','ControlCenter\Agenda.cs','/win32manifest:ControlCenter\app.manifest')
    Launcher=@('WinDis','Shared\Launcher.cs')
 }
 foreach($entry in $targets.GetEnumerator()){
    if($Component -ne 'All' -and $Component -ne $entry.Key -and !($Component -eq 'Icons' -and $entry.Key -eq 'Removal')){continue}
    $out=$entry.Value[0]+$suffix+'.exe'
    $opts=@($entry.Value|Select-Object -Skip 1)
    if($entry.Key -in 'Icons','ControlCenter'){
        $opts+='Shared\SessionMedia.cs'
        if($entry.Key -eq 'Icons'){$opts+="/r:$fx\WPF\UIAutomationClient.dll"}
        $opts+=$packageRefs
        $opts+=@("/r:$meta\Windows.Media.winmd","/r:$meta\Windows.Storage.winmd","/r:$fx\System.Web.Extensions.dll","/r:$fx\System.Net.Http.dll")
    }
    if($entry.Key -eq 'ControlCenter'){$opts+='ControlCenter\Playback.cs'}
    if($entry.Key -eq 'Removal'){$opts+=$packageRefs}
    if($entry.Key -in 'Dock','Launchpad','Finder','Icons','Removal'){$opts+='Shared\RemovalMenu.cs'}
    if($entry.Key -in 'Icons','Launchpad'){$opts+='Shared\InstalledApps.cs'}
    if($entry.Key -in 'Dock','Launchpad'){$opts+='Shared\AppArtwork.cs'}
    if($entry.Key -notin 'Launcher','Keys'){$opts+='Shared\Glass.cs'}
    if($entry.Key -notin 'Finder','Keys'){$opts+='/win32icon:assets\brand\WinDis.ico'}
    & "$fx\csc.exe" /nologo /target:winexe /platform:x64 /codepage:65001 /optimize+ "/out:$out" @refs @opts
    if($LASTEXITCODE -ne 0){$errors+=$out}else{"Built $out"}
 }
 if($errors.Count){throw "Build failed $errors"}
}finally{Pop-Location}
if($Component -eq 'All' -and !$Stage){
 $root=Split-Path $PSScriptRoot -Parent
 & (Join-Path $root 'Trash\Build.ps1')
 & (Join-Path $root 'Guard\Build-NativeGuards.ps1') -Zig $Zig
 & (Join-Path $root 'Activate-WinDis.ps1') -CheckOnly
}
