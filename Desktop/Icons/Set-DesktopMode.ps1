param([Parameter(Mandatory=$true)][ValidateSet("WinDis","Windows","Recover","Status")][string]$Mode)
$ErrorActionPreference='Stop'
$root=Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
. (Join-Path $root 'Common.ps1')
$modePath=Join-Path $PSScriptRoot 'desktop-mode.txt'
$mutex=[Threading.Mutex]::new($false,'Local\WinDis.DesktopMode')
$held=$false
function CurrentMode {if(Test-Path -LiteralPath $modePath){if((Get-Content -LiteralPath $modePath -Raw).Trim() -eq 'Windows'){return 'Windows'}};return 'WinDis'}
function WriteMode([string]$value){$temp=Join-Path $PSScriptRoot ('desktop-mode-'+[Guid]::NewGuid().ToString('N')+'.tmp');[IO.File]::WriteAllText($temp,$value);Move-Item -LiteralPath $temp -Destination $modePath -Force}
function OwnProcess([string]$name,[string]$expected){@(Get-Process -Name $name -ErrorAction SilentlyContinue|Where-Object {$_.Path -eq $expected})}
function Probe {
 Start-Process -FilePath $Paths.DesktopGuard -ArgumentList '--probe' -WindowStyle Hidden -Wait
 Get-Content -LiteralPath (Join-Path $PSScriptRoot 'desktop-guard-status.txt')
}
try{
 try{$held=$mutex.WaitOne(5000)}catch [Threading.AbandonedMutexException]{$held=$true}
 if(!$held){throw 'Desktop mode change already in progress'}
 if($Mode -eq 'Status'){ "Mode=$(CurrentMode)";Probe;return}
 if($Mode -eq 'Recover' -and (CurrentMode) -eq 'Windows'){return}
 if($Mode -eq 'Windows'){
   WriteMode 'Windows'
   Start-Process -FilePath $Paths.DesktopGuard -ArgumentList '--restore' -WindowStyle Hidden -Wait
   foreach($p in (OwnProcess 'WinDis.DesktopGuard' $Paths.DesktopGuard)){if(!$p.WaitForExit(1600)){throw 'Desktop guard is still exiting; native layer restored; retry'}}
   foreach($p in (OwnProcess 'WinDisDesktopIcons' $Paths.DesktopIcons)){Stop-Process -Id $p.Id; $null=$p.WaitForExit(2000)}
   Start-Process -FilePath $Paths.DesktopGuard -ArgumentList '--restore' -WindowStyle Hidden -Wait
   Start-Sleep -Milliseconds 250; "Mode=Windows";Probe;return
 }
 if($Mode -eq 'WinDis'){WriteMode 'WinDis'}
 # Do not stop a healthy overlay; a dead/missing guard can be restarted alone.
 Start-DesktopIcons
 Start-Sleep -Milliseconds 750
 "Mode=WinDis";Probe
} finally {if($held){$mutex.ReleaseMutex()};$mutex.Dispose()}
