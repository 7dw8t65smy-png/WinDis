. (Join-Path $PSScriptRoot 'Common.ps1')
if(-not(Test-Path -LiteralPath $StateFile)){ Write-Output 'No active snapshot.'; return }
$s=Get-Content -LiteralPath $StateFile -Raw | ConvertFrom-Json
Stop-WinDis
$issues=@()
if(Test-Path -LiteralPath (Join-Path $PSScriptRoot 'State\sound-original.json')){
 try { & (Join-Path $PSScriptRoot 'Tools\SoundTheme.ps1') -Mode Restore } catch { $issues+="Audio $($_.Exception.Message)" }
}
try{[WinDisNative]::TaskbarSet([uint32]$s.taskbar)}catch{$issues+="Taskbar $($_.Exception.Message)"}
try{
 Set-ItemProperty 'HKCU:\Control Panel\Desktop' WallpaperStyle $s.wallpaperStyle
 Set-ItemProperty 'HKCU:\Control Panel\Desktop' TileWallpaper $s.tileWallpaper
 $wall=$s.wallpaper
 # Windows may overwrite its transcoded cache during a change; use original backup.
 if(Test-Path -LiteralPath $s.wallpaperBackup -PathType Leaf){$wall=$s.wallpaperBackup}
 if(-not [WinDisNative]::SystemParametersInfo(20,0,$wall,3)){throw 'Restore wallpaper failed'}
 if($null -ne $s.transparency){Set-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize' EnableTransparency ([int]$s.transparency)}
}catch{$issues+=$_.Exception.Message}

if($s.createdStartup -and (Test-Path -LiteralPath $s.startup)){Remove-Item -LiteralPath $s.startup -Force}
if($s.createdRestore -and (Test-Path -LiteralPath $s.restore)){Remove-Item -LiteralPath $s.restore -Force}
$style=Join-Path $Root 'Desktop\Style\Set-DesktopStyle.ps1'
$styleBackup=Join-Path $Root 'Desktop\Style\original-style.json'
if((Test-Path -LiteralPath $style) -and (Test-Path -LiteralPath $styleBackup)){
 try{
   & $style -Mode Restore
   Move-Item -LiteralPath $styleBackup -Destination (Join-Path $State ('desktop-style-restored-'+(Get-Date -Format 'yyyyMMdd-HHmmss')+'.json'))
 }catch{$issues+=$_.Exception.Message}
}
$route=Join-Path $Root 'FolderRouting.ps1'
if((Test-Path -LiteralPath $route) -and (Test-Path -LiteralPath (Join-Path $State 'folder-routing.json'))){try{& $route -Mode Restore}catch{$issues+=$_.Exception.Message}}
Refresh-Icons
if($issues.Count){$issues | Write-Warning; throw 'Some original settings need manual review; snapshot retained.'}
Move-Item -LiteralPath $StateFile -Destination (Join-Path $State ('restored-'+(Get-Date -Format 'yyyyMMdd-HHmmss')+'.json'))
'Original Windows appearance restored.'
