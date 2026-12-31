# Run built-in checks in a disposable copy. Do not start the shell or change system settings.
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$out=Join-Path $root 'QA'
[void][IO.Directory]::CreateDirectory($out)
& (Join-Path $root 'Activate-WinDis.ps1') -CheckOnly
& (Join-Path $root 'Tools\SoundTheme.ps1') -Mode Check
$tests=@(
 @('WinDis','--check'),
 @('Keys\WinDis.Keys','--selftest'),
 @('Guard\WinDis.TaskbarGuard','--selftest'),
 @('Desktop\Icons\WinDis.DesktopGuard','--selftest'),
 @('Desktop\Icons\WinDisDesktopIcons','--widgets-test'),
 @('Desktop\Icons\WinDisDesktopIcons','--gesture-test'),
 @('Launchpad\WinDis.Launchpad','--spotlight-test'),
 @('Launchpad\WinDis.Launchpad','--overview-test'),
 @('Finder\WinDisFinder','--preview-test'),
 @('Finder\WinDisFinder','--tabs-test'),
 @('Finder\WinDisFinder','--motion-test'),
 @('Finder\WinDisFinder','--caption-test'),
 @('Desktop\WinDisTopBar',('--layout-selftest "' + $out + '\menubar.txt"')),
 @('Launchpad\WinDis.Launchpad','--ui-test --gallery'),
 @('Launchpad\WinDis.Launchpad','--motion-test'),
 @('Dock\WinDis.Dock','--smoke'),
 @('Finder\WinDisFinder','--reference-test --gallery'),
 @('Finder\WinDisFinder','--selection-test'),
 @('Finder\WinDisFinder','--favorites-test'),
 @('Finder\WinDisFinder','--transfer-test'),
 @('ControlCenter\WinDis.ControlCenter','--snapshot'),
 @('ControlCenter\WinDis.ControlCenter','--snapshot --settings --category=desktop'),
 @('ControlCenter\WinDis.ControlCenter','--snapshot --settings --category=sound'),
 @('ControlCenter\WinDis.ControlCenter','--placement-selftest'),
 @('ControlCenter\WinDis.ControlCenter','--outside-selftest'),
 @('ControlCenter\WinDis.ControlCenter','--settings-audit')
)
$errors=0
foreach($test in $tests){
 $exe=Join-Path $root ($test[0]+'.exe')
 $p=Start-Process -FilePath $exe -ArgumentList $test[1] -WorkingDirectory (Split-Path $exe) -WindowStyle Hidden -PassThru
 if(!$p.WaitForExit(30000)){
   if(!$p.HasExited -and $p.Path -eq $exe){$p.Kill()}
   $code='TIMEOUT'
 }else{$p.WaitForExit();$code=$p.ExitCode}
 "$($test[0]) $($test[1]) = $code"
 if($code -ne 0){$errors++}
}
if($errors){throw "Failed $errors check(s)"}
