# Run in a clean source tree after Build.ps1. Include only runtime files.
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$out=Join-Path $root 'Dist'
[void][IO.Directory]::CreateDirectory($out)
$zip=Join-Path $out 'WinDis-5.0.2-win-x64.zip'
if(Test-Path -LiteralPath $zip){throw "Archive already exists at $zip"}
$files=@(
 'WinDis.exe','README.md','START.txt','Start.vbs','Restore.vbs','Run-WinDis.vbs',
 'Common.ps1','Activate-WinDis.ps1','Restore-WinDis.ps1','Start-WinDis.ps1','FolderRouting.ps1',
 'ControlCenter\WinDis.ControlCenter.exe','ControlCenter\Slider.xaml','ControlCenter\TrayScrollbar.xaml',
 'Desktop\WinDisTopBar.exe','Desktop\WinDis-Wallpaper.png','Desktop\WinDis-Landscape.png',
 'Desktop\Icons\Set-DesktopMode.ps1','Desktop\Icons\WinDisDesktopIcons.exe','Desktop\Icons\WinDis.DesktopGuard.exe',
 'Desktop\Style\Set-DesktopStyle.ps1','Dock\WinDis.Dock.exe','Finder\WinDisFinder.exe',
 'Guard\WinDis.TaskbarGuard.exe','Keys\WinDis.Keys.exe','Launchpad\WinDis.Launchpad.exe',
 'Tools\SoundTheme.ps1','Tools\Shortcuts.ps1','Trash\WinDis.Trash.exe'
)
foreach($folder in 'brand','icons-v2','icons-v3','icons-v4','sounds'){
 $path=Join-Path $root "assets\$folder"
 $files+=Get-ChildItem -LiteralPath $path -File | Where-Object Extension -in '.png','.ico','.wav','.svg' | ForEach-Object {"assets\$folder\$($_.Name)"}
}
foreach($file in $files){
 if(!(Test-Path -LiteralPath (Join-Path $root $file) -PathType Leaf)){throw "Missing $file"}
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
Add-Type -AssemblyName System.IO.Compression
$archive=[IO.Compression.ZipFile]::Open($zip,[IO.Compression.ZipArchiveMode]::Create)
try{
 foreach($file in $files){
  $path=Join-Path $root $file
  $dest='WinDis/'+$file.Replace('\','/')
  [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,$path,$dest,[IO.Compression.CompressionLevel]::Optimal)
 }
}finally{$archive.Dispose()}
Get-FileHash -LiteralPath $zip -Algorithm SHA256
