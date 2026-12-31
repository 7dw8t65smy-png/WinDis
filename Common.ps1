$ErrorActionPreference='Stop'
$Root=$PSScriptRoot
$Paths=@{
 Dock=(Join-Path $Root 'Dock\WinDis.Dock.exe')
 Finder=(Join-Path $Root 'Finder\WinDisFinder.exe')
 Control=(Join-Path $Root 'ControlCenter\WinDis.ControlCenter.exe')
 Top=(Join-Path $Root 'Desktop\WinDisTopBar.exe')
 Guard=(Join-Path $Root 'Guard\WinDis.TaskbarGuard.exe')
 Launchpad=(Join-Path $Root 'Launchpad\WinDis.Launchpad.exe')
 Keys=(Join-Path $Root 'Keys\WinDis.Keys.exe')
 DesktopIcons=(Join-Path $Root 'Desktop\Icons\WinDisDesktopIcons.exe')
 DesktopGuard=(Join-Path $Root 'Desktop\Icons\WinDis.DesktopGuard.exe')
 Wallpaper=(Join-Path $Root 'Desktop\WinDis-Wallpaper.png')
 BrandIcon=(Join-Path $Root 'assets\brand\WinDis.ico')
 RestoreScript=(Join-Path $Root 'Restore.vbs')
 StartupScript=(Join-Path $Root 'Start.vbs')
 HostScript=(Join-Path $Root 'Run-WinDis.vbs')
 RestoreAction=(Join-Path $Root 'Restore-WinDis.ps1')
 StartupAction=(Join-Path $Root 'Start-WinDis.ps1')
 SoundTheme=(Join-Path $Root 'Tools\SoundTheme.ps1')
 Removal=(Join-Path $Root 'Trash\WinDis.Remove.exe')
 Trash=(Join-Path $Root 'Trash\WinDis.Trash.exe')

}
$State=Join-Path $Root 'State'
$StateFile=Join-Path $State 'original.json'
$DesktopPath=[Environment]::GetFolderPath('Desktop')
$StartupPath=Join-Path ([Environment]::GetFolderPath('Startup')) 'WinDis.lnk'
$RestoreShortcut=Join-Path $DesktopPath 'WinDis - Restore Windows.lnk'
$NativeCode=@"
using System;
using System.Runtime.InteropServices;
public static class WinDisNative {
 [StructLayout(LayoutKind.Sequential)] public struct RECT { public int left,top,right,bottom; }
 [StructLayout(LayoutKind.Sequential)] public struct APPBARDATA { public int cbSize; public IntPtr hWnd; public uint uCallbackMessage,uEdge; public RECT rc; public IntPtr lParam; }
 [DllImport("shell32.dll")] static extern UIntPtr SHAppBarMessage(uint dwMessage, ref APPBARDATA data);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string cls,string title);
 [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)] public static extern bool SystemParametersInfo(uint action,uint param,string value,uint flags);
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] public static extern bool WritePrivateProfileString(string section,string key,string value,string path);
 [DllImport("shell32.dll",CharSet=CharSet.Unicode)] public static extern void SHChangeNotify(uint ev,uint flags,string p1,IntPtr p2);
 public static uint TaskbarGet() { var d=new APPBARDATA(); d.cbSize=Marshal.SizeOf(d); d.hWnd=FindWindow("Shell_TrayWnd",null); if(d.hWnd==IntPtr.Zero) throw new Exception("Taskbar not present"); return SHAppBarMessage(4,ref d).ToUInt32(); }
 public static void TaskbarSet(uint flags){ var d=new APPBARDATA();d.cbSize=Marshal.SizeOf(d);d.hWnd=FindWindow("Shell_TrayWnd",null); if(d.hWnd==IntPtr.Zero) throw new Exception("Taskbar not present");d.lParam=new IntPtr((long)flags);SHAppBarMessage(10,ref d); }
}
"@
if(-not ('WinDisNative' -as [type])){ Add-Type -TypeDefinition $NativeCode }
function Write-State($value) {
 $temp=Join-Path $State 'original.next.json'
 $value | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $temp -Encoding UTF8
 Move-Item -LiteralPath $temp -Destination $StateFile -Force
}
function Set-Shortcut($file,$target,[string]$argumentText,$icon,$work) {
 $ws=New-Object -ComObject WScript.Shell
 $sc=$ws.CreateShortcut($file); $sc.TargetPath=$target; $sc.Arguments=$argumentText; $sc.IconLocation=$icon; $sc.WorkingDirectory=$work; $sc.Save()
}
function Stop-WinDis {
 if(Test-Path -LiteralPath $Paths.DesktopGuard){Start-Process -FilePath $Paths.DesktopGuard -ArgumentList '--restore' -WindowStyle Hidden -Wait; Start-Sleep -Milliseconds 550}
 if(Test-Path -LiteralPath $Paths.Guard){Start-Process -FilePath $Paths.Guard -ArgumentList '--restore' -WindowStyle Hidden -Wait; Start-Sleep -Milliseconds 400}
 foreach($p in (Get-Process -Name 'WinDisDesktopIcons','WinDis.Keys','WinDis.Launchpad','WinDis.Dock','WinDisTopBar','WinDisFinder','WinDis.Finder','WinDis.ControlCenter','WinDis.Trash' -ErrorAction SilentlyContinue)) {
   if($p.Path -and $p.Path.StartsWith("$Root\",[StringComparison]::OrdinalIgnoreCase)) { Stop-Process -Id $p.Id -ErrorAction SilentlyContinue }
 }
}
function Start-WinDis {
 if(!(Test-Path -LiteralPath $StateFile)){throw 'Activate WinDis before starting the desktop.'}
 foreach($name in @('Dock','Finder','Control','Top','Guard','Launchpad','Keys','DesktopIcons','DesktopGuard','Removal')){ if(-not(Test-Path -LiteralPath $Paths[$name] -PathType Leaf)){throw "Missing $name"} }
 $finder='--explorer="'+$Paths.Finder+'"'
 $control='--control="'+$Paths.Control+'"'
 if(-not(Get-Process -Name 'WinDis.Dock' -ErrorAction SilentlyContinue)){Start-Process -FilePath $Paths.Dock -ArgumentList "$finder $control" -WorkingDirectory (Split-Path $Paths.Dock) }
 if(-not(Get-Process -Name 'WinDisTopBar' -ErrorAction SilentlyContinue)){Start-Process -FilePath $Paths.Top -WorkingDirectory (Split-Path $Paths.Top) }
 if(-not(Get-Process -Name 'WinDis.TaskbarGuard' -ErrorAction SilentlyContinue)){
   $d=Get-Process -Name 'WinDis.Dock' -ErrorAction Stop | Where-Object {$_.Path -eq $Paths.Dock} | Select-Object -First 1
   if($null -eq $d){throw 'Dock process not found; taskbar not hidden.'}
   Start-Process -FilePath $Paths.Guard -ArgumentList "--dock-pid=$($d.Id)" -WindowStyle Hidden
 }
 if((Test-Path -LiteralPath (Join-Path $Root 'Launchpad\keep-warm.flag')) -and -not(Get-Process -Name 'WinDis.Launchpad' -ErrorAction SilentlyContinue | Where-Object {$_.Path -eq $Paths.Launchpad})){
   $d=Get-Process -Name 'WinDis.Dock' -ErrorAction Stop | Where-Object {$_.Path -eq $Paths.Dock} | Select-Object -First 1
   if($null -ne $d){Start-Process -FilePath $Paths.Launchpad -ArgumentList "--resident --dock-pid $($d.Id)" -WorkingDirectory (Split-Path $Paths.Launchpad) -WindowStyle Hidden}
 }
 if(-not(Get-Process -Name 'WinDis.Keys' -ErrorAction SilentlyContinue)){
   $d=Get-Process -Name 'WinDis.Dock' -ErrorAction Stop | Where-Object {$_.Path -eq $Paths.Dock} | Select-Object -First 1
   if($null -eq $d){throw 'Dock process not found; Windows-key override remains off.'}
   $key=Start-Process -FilePath $Paths.Keys -ArgumentList "--dock-pid $($d.Id)" -WindowStyle Hidden -PassThru
   Start-Sleep -Milliseconds 250
   if($key.HasExited){throw "Windows-key handler did not start: $($key.ExitCode)"}
 }
 Start-DesktopIcons
}
function Start-DesktopIcons {
 $modePath=Join-Path $Root 'Desktop\Icons\desktop-mode.txt'
 if((Test-Path -LiteralPath $modePath) -and ((Get-Content -LiteralPath $modePath -Raw).Trim() -eq 'Windows')){return}
 if(-not(Get-Process -Name 'WinDisDesktopIcons' -ErrorAction SilentlyContinue)){
   Start-Process -FilePath $Paths.DesktopIcons -WorkingDirectory (Split-Path $Paths.DesktopIcons)
   Start-Sleep -Milliseconds 350
 }
 if(-not(Get-Process -Name 'WinDis.DesktopGuard' -ErrorAction SilentlyContinue)){
   $d=Get-Process -Name 'WinDisDesktopIcons' -ErrorAction SilentlyContinue | Where-Object {$_.Path -eq $Paths.DesktopIcons} | Select-Object -First 1
   if($null -ne $d){Start-Process -FilePath $Paths.DesktopGuard -ArgumentList "--desktop-pid=$($d.Id)" -WindowStyle Hidden}
 }
}
function Refresh-Icons { [WinDisNative]::SHChangeNotify(0x08000000,0,$null,[IntPtr]::Zero) }
