param([ValidateSet('Apply','Restore','Probe')][string]$Mode='Probe')
$ErrorActionPreference='Stop'
$root=$PSScriptRoot
$path='Software\Classes\Directory\shell'
$verb='WinDisFinder'
$verbPath="$path\$verb"
$backup=Join-Path $root 'State\folder-routing.json'
$finder=Join-Path $root 'Finder\WinDisFinder.exe'
$icon=Join-Path $root 'assets\icons-v2\finder.ico'
$command='"'+$finder+'" "%1"'
$rk=[Microsoft.Win32.Registry]::CurrentUser
function Get-State{
 $k=$rk.OpenSubKey($path)
 if($null -eq $k){return [pscustomobject]@{Exists=$false;Present=$false;Value=$null;VerbExists=$false;Command=$null}}
 try{$v=$rk.OpenSubKey("$verbPath\command");$cmd=$null;if($v){try{$cmd=$v.GetValue('',$null)}finally{$v.Dispose()}};[pscustomobject]@{Exists=$true;Present=($k.GetValueNames() -contains '');Value=$k.GetValue('',$null);VerbExists=($k.GetSubKeyNames() -contains $verb);Command=$cmd}}finally{$k.Dispose()}
}
function Notify{
 . (Join-Path $root 'Common.ps1')
 Refresh-Icons
}
if($Mode-eq 'Probe'){Get-State|ConvertTo-Json;return}
if($Mode-eq 'Apply'){
 if(-not(Test-Path -LiteralPath $finder)){throw 'Finder not present.'}
 if(Test-Path -LiteralPath $backup){throw 'Routing already applied; restore first.'}
 $s=Get-State
 if($s.VerbExists){throw 'Existing WinDisFinder verb not owned by this activation.'}
 $dirKey=$rk.OpenSubKey('Software\Classes\Directory')
 $directoryExists=$null-ne $dirKey;if($dirKey){$dirKey.Dispose()}
 $kind='String';if($s.Present){$x=$rk.OpenSubKey($path);try{$kind=$x.GetValueKind('').ToString()}finally{$x.Dispose()}}
 @{shellExists=$s.Exists;directoryExists=$directoryExists;defaultPresent=$s.Present;defaultValue=$s.Value;defaultKind=$kind;command=$command} | ConvertTo-Json | Set-Content -LiteralPath $backup -Encoding UTF8
 try{
  $k=$rk.CreateSubKey($path);$v=$k.CreateSubKey($verb);$c=$v.CreateSubKey('command')
  try{$v.SetValue('MUIVerb','WinDis Finder',[Microsoft.Win32.RegistryValueKind]::String);$v.SetValue('Icon',$icon,[Microsoft.Win32.RegistryValueKind]::String);$c.SetValue('',$command,[Microsoft.Win32.RegistryValueKind]::String);$k.SetValue('',$verb,[Microsoft.Win32.RegistryValueKind]::String)}finally{$c.Dispose();$v.Dispose();$k.Dispose()}
  if((Get-State).Command -ne $command -or (Get-State).Value -ne $verb){throw 'Routing verification failed'}
 }catch{& $PSCommandPath -Mode Restore;throw}
 Notify;Get-State|ConvertTo-Json;return
}
if(-not(Test-Path -LiteralPath $backup)){return}
$s=Get-Content -LiteralPath $backup -Raw|ConvertFrom-Json
$k=$rk.OpenSubKey($path,$true)
if($null -eq $k){throw 'Routing registry state missing; backup retained'}
try{
 $now=Get-State
 if($now.Value -eq $verb){
   if($s.defaultPresent){$k.SetValue('',[string]$s.defaultValue,[Microsoft.Win32.RegistryValueKind]$s.defaultKind)}
   else{$k.DeleteValue('',$false)}
 }
 if($now.VerbExists){
  if($now.Command -ne $s.command){throw 'WinDis folder verb changed; not deleting it'}
  $k.DeleteSubKeyTree($verb,$false)
 }
 $shellEmpty=$k.ValueCount-eq 0 -and $k.SubKeyCount-eq 0
}finally{$k.Dispose()}
if(-not $s.shellExists -and $shellEmpty){$rk.DeleteSubKey($path,$false)}
$d=$rk.OpenSubKey('Software\Classes\Directory',$true)
if($d){$empty=$d.ValueCount-eq 0 -and $d.SubKeyCount-eq 0;$d.Dispose();if($empty -and -not $s.directoryExists){$rk.DeleteSubKey('Software\Classes\Directory',$false)}}
Move-Item -LiteralPath $backup -Destination (Join-Path $root ('State\folder-routing-restored-'+(Get-Date -Format 'yyyyMMdd-HHmmss')+'.json'))
Notify;Get-State|ConvertTo-Json
