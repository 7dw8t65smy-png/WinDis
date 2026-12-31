# Run in a clean source tree after Build.ps1. Include only runtime files.
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$out=Join-Path $root 'Dist'
[void][IO.Directory]::CreateDirectory($out)
$zip=Join-Path $out 'WinDis-5.4.0-win-x64.zip'
if(Test-Path -LiteralPath $zip){throw "Archive already exists at $zip"}
$files=@(
 'WinDis.exe','README.md','CHANGELOG.md','START.txt','Start.vbs','Restore.vbs','Run-WinDis.vbs',
 'docs\media\widgets.png','docs\media\apps.png','docs\media\live.png','docs\media\composer.png','docs\media\board.png',
 'Common.ps1','Activate-WinDis.ps1','Restore-WinDis.ps1','Start-WinDis.ps1','FolderRouting.ps1',
 'ControlCenter\WinDis.ControlCenter.exe','ControlCenter\Slider.xaml','ControlCenter\TrayScrollbar.xaml',
 'Desktop\WinDisTopBar.exe','Desktop\WinDis-Wallpaper.png','Desktop\WinDis-Landscape.png','Desktop\WinDis-Night.png',
 'Desktop\Icons\Set-DesktopMode.ps1','Desktop\Icons\WinDisDesktopIcons.exe','Desktop\Icons\WinDis.DesktopGuard.exe',
 'Desktop\Style\Set-DesktopStyle.ps1','Dock\WinDis.Dock.exe','Finder\WinDisFinder.exe',
 'Guard\WinDis.TaskbarGuard.exe','Keys\WinDis.Keys.exe','Launchpad\WinDis.Launchpad.exe',
 'Tools\SoundTheme.ps1','Tools\Shortcuts.ps1','Trash\WinDis.Trash.exe','Trash\WinDis.Remove.exe'
)
foreach($folder in 'brand','icons-v2','icons-v3','icons-v4','sounds'){
 $path=Join-Path $root "assets\$folder"
 $files+=Get-ChildItem -LiteralPath $path -File | Where-Object Extension -in '.png','.ico','.wav','.svg' | ForEach-Object {"assets\$folder\$($_.Name)"}
}
foreach($file in $files){
 $path=Join-Path $root $file
 if(!(Test-Path -LiteralPath $path -PathType Leaf)){throw "Missing $file"}
 if($file.EndsWith('.exe')){
  $reader=[IO.BinaryReader]::new([IO.File]::OpenRead($path))
  try{
   $reader.BaseStream.Position=0x3C
   $reader.BaseStream.Position=$reader.ReadUInt32()
   if($reader.ReadUInt32() -ne 0x4550 -or $reader.ReadUInt16() -ne 0x8664){throw "Expected an x64 executable at $file"}
  }finally{$reader.Dispose()}
 }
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
$hash=Get-FileHash -LiteralPath $zip -Algorithm SHA256
($hash.Hash.ToLowerInvariant()+'  '+[IO.Path]::GetFileName($zip)) | Set-Content -LiteralPath (Join-Path $out 'SHA256SUMS.txt') -Encoding ascii
$hash
