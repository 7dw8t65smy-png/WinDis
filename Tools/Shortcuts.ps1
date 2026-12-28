$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$target=(Resolve-Path -LiteralPath (Join-Path $root 'WinDis.exe')).Path
$icon=(Resolve-Path -LiteralPath (Join-Path $root 'assets\brand\WinDis.ico')).Path
$ws=New-Object -ComObject WScript.Shell
foreach($folder in 'DesktopDirectory','Programs'){
  $path=Join-Path ([Environment]::GetFolderPath($folder)) 'WinDis.lnk'
  $exists=Test-Path -LiteralPath $path
  $link=$ws.CreateShortcut($path)
  if($exists -and $link.TargetPath -ne $target){throw "An unrelated shortcut already exists at $path"}
  $link.TargetPath=$target
  $link.WorkingDirectory=$root
  $link.IconLocation="$icon,0"
  $link.Description='WinDis'
  $link.Save()
  $check=$ws.CreateShortcut($path)
  if($check.TargetPath -ne $target -or $check.IconLocation.Replace(' ','') -ne "$icon,0".Replace(' ','')){throw "Shortcut failed verification $path"}
  $path
}
