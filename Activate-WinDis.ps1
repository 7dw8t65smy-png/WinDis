param([switch]$CheckOnly,[switch]$RouteFolders)
. (Join-Path $PSScriptRoot 'Common.ps1')
foreach($key in $Paths.psbase.Keys){if(-not(Test-Path -LiteralPath $Paths[$key] -PathType Leaf)){throw "Missing $key at $($Paths[$key])"}}
$before=[WinDisNative]::TaskbarGet()
if($CheckOnly){ "All components present; taskbar state=$before; desktop=$DesktopPath"; return }
if(Get-Process -Name 'WinDisTopBar','WinDis.Dock','WinDisDesktopIcons','WinDis.DesktopGuard','WinDis.TaskbarGuard' -ErrorAction SilentlyContinue){throw 'Another instance is active. Restore Windows in that installation first.'}
if(Test-Path -LiteralPath $StateFile){throw 'WinDis already has a restore snapshot. Use Start-WinDis.ps1 or restore before reapplying.'}
if((Test-Path -LiteralPath $StartupPath) -or (Test-Path -LiteralPath $RestoreShortcut)){throw 'WinDis shortcut already exists; refusing to overwrite it.'}
New-Item -ItemType Directory -Path $State -Force | Out-Null
$deskReg=Get-ItemProperty 'HKCU:\Control Panel\Desktop'
$theme=Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize'
$backupDir=Join-Path $State ([Guid]::NewGuid().ToString()); New-Item -ItemType Directory -Path $backupDir -Force | Out-Null
$backupWall=Join-Path $backupDir 'wallpaper-original.jpg'
if($deskReg.WallPaper -and (Test-Path -LiteralPath $deskReg.WallPaper -PathType Leaf)){Copy-Item -LiteralPath $deskReg.WallPaper -Destination $backupWall -Force; if((Get-Item $backupWall).Length -eq 0){throw 'Wallpaper backup empty'}}

$original=@{version=1;taskbar=[int]$before;wallpaper=[string]$deskReg.WallPaper;wallpaperStyle=[string]$deskReg.WallpaperStyle;tileWallpaper=[string]$deskReg.TileWallpaper;wallpaperBackup=$backupWall;transparency=$theme.EnableTransparency;startup=$StartupPath;restore=$RestoreShortcut;createdStartup=$false;createdRestore=$false}
Write-State $original
try {
 Set-ItemProperty 'HKCU:\Control Panel\Desktop' WallpaperStyle '10'; Set-ItemProperty 'HKCU:\Control Panel\Desktop' TileWallpaper '0'
 if(-not [WinDisNative]::SystemParametersInfo(20,0,$Paths.Wallpaper,3)){throw 'Wallpaper activation failed'}
 Set-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize' EnableTransparency 1

 $style=Join-Path $Root 'Desktop\Style\Set-DesktopStyle.ps1'
 if(Test-Path -LiteralPath $style){& $style -Mode Apply -IconPixels 80 -FontPoints 9 -Weight 400}
 $route=Join-Path $Root 'FolderRouting.ps1'
 if($RouteFolders -and (Test-Path -LiteralPath $route)){& $route -Mode Apply}
 Refresh-Icons
 [WinDisNative]::TaskbarSet([uint32]($before -bor 1))
 Start-Sleep -Milliseconds 400
 if(-not ([WinDisNative]::TaskbarGet() -band 1)){throw 'Native taskbar auto-hide did not take effect'}
 # Taskbar remains installed and accessible at edge or via Windows key.
 $wscript=Join-Path $env:SystemRoot 'System32\wscript.exe'
 Set-Shortcut $StartupPath $wscript ('"'+(Join-Path $Root 'Start.vbs')+'"') ((Join-Path $Root 'assets\brand\WinDis.ico')+',0') $Root
 $original.createdStartup=$true;Write-State $original
 Set-Shortcut $RestoreShortcut $wscript ('"'+(Join-Path $Root 'Restore.vbs')+'"') ($Paths.BrandIcon+',0') $Root
 $original.createdRestore=$true;Write-State $original
 Start-WinDis
 'WinDis activated.'
} catch {
 Write-Error -ErrorAction Continue $_
 & (Join-Path $Root 'Restore-WinDis.ps1')
 throw
}
