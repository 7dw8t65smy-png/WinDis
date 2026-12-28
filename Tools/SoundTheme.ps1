param([ValidateSet('Apply','Restore','Status','Check')] [string]$Mode='Status')
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$folder=Join-Path $root 'assets\sounds'
$save=Join-Path $root 'State\sound-original.json'
$scheme='WinDis.Glass'
$reg=[Microsoft.Win32.Registry]::CurrentUser
$base='AppEvents\Schemes'
$key=$reg.OpenSubKey($base,$true)
$current=$key.GetValue('')
$targets=@{
 '.Default'='touch';CriticalBatteryAlarm='power';DeviceConnect='connect';DeviceDisconnect='disconnect';DeviceFail='alert'
 FaxBeep='inbox';LowBatteryAlarm='power';MailBeep='inbox';MessageNudge='message'
 'Notification.Default'='message';'Notification.IM'='message';'Notification.Mail'='inbox';'Notification.Proximity'='connect'
 'Notification.Reminder'='reminder';'Notification.SMS'='message';ProximityConnection='connect'
 SystemAsterisk='touch';SystemExclamation='alert';SystemHand='alert';SystemNotification='message'
 WindowsLogon='connect';WindowsUAC='alert';WindowsUnlock='touch'
 DisNumbersSound='touch';HubOffSound='disconnect';HubOnSound='connect';HubSleepSound='power'
 MisrecoSound='alert';PanelSound='touch';AppGPFault='alert';SystemQuestion='touch'
}
$alarms=@('reminder')*10
$calls=@('call')*10
for($i=0;$i -lt 10;$i++){
 $suffix=if($i){[string]($i+1)}else{''}
 $targets["Notification.Looping.Alarm$suffix"]=$alarms[$i];$targets["Notification.Looping.Call$suffix"]=$calls[$i]
}
function Broadcast-WinDisSounds {
 if (-not ('WinDisAudioRefresh' -as [type])) {
 Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class WinDisAudioRefresh {
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]
 public static extern IntPtr SendMessageTimeout(IntPtr h,uint msg,UIntPtr a,string b,uint flags,uint ms,out UIntPtr r);
}
'@
 }
 $r=[UIntPtr]::Zero
 [void][WinDisAudioRefresh]::SendMessageTimeout([IntPtr]0xffff,26,[UIntPtr]::Zero,'AppEvents',2,250,[ref]$r)
}
function Set-WinDisValue($path,$val,$kind) {
 $k=$reg.CreateSubKey($path)
 try{$k.SetValue('',[string]$val,[Microsoft.Win32.RegistryValueKind]$kind)}finally{$k.Dispose()}
}
function Undo-WinDisTheme($obj) {
 foreach($rec in $obj.Rows){
   if(!$rec.Next){continue}
   $k=$reg.OpenSubKey($rec.Path+'\.Current')
   if(!$k){continue}
   $ours=$k.GetValue('') -eq $rec.Next;$k.Dispose()
   if($ours){Set-WinDisValue ($rec.Path+'\.Current') $rec.Old $rec.Kind}
 }
 if($key.GetValue('') -eq $scheme){$key.SetValue('',[string]$obj.Previous)}
 Broadcast-WinDisSounds
}
if($Mode -eq 'Restore'){
 if(Test-Path -LiteralPath $save){
   $saved=Get-Content -Raw -LiteralPath $save|ConvertFrom-Json
   if($current -eq $scheme){Undo-WinDisTheme $saved}
   Move-Item -LiteralPath $save -Destination (Join-Path $root ('State\sounds-restored-'+[guid]::NewGuid()+'.json'))
 }
 return
}
$rows=@(foreach($app in $key.OpenSubKey('Apps').GetSubKeyNames()){
 foreach($name in $key.OpenSubKey("Apps\$app").GetSubKeyNames()){
  $rel="$base\Apps\$app\$name"
  $k=$reg.OpenSubKey("$rel\.Current");if(!$k){continue}
  $value=$k.GetValue('', '',[Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
  $kind=if($value){[string]$k.GetValueKind('')}else{'String'}
  $k.Dispose()
  $next=''
  if($value -and $targets.ContainsKey($name)){
   $next=Join-Path $folder ($targets[$name]+'.wav')
   $buf=[IO.File]::ReadAllBytes($next)
   if($name -like 'Notification.Looping.*'){
      # Windows repeats the file until the user dismisses the toast.
      if([Text.Encoding]::ASCII.GetString($buf,36,4) -ne 'data'){throw 'Expected a 44-byte PCM header'}
      $delay=if($name -like '*.Call*'){1.65}else{1.1}
      $size=[int]($delay*[BitConverter]::ToInt32($buf,28))
      $padded=[byte[]]::new($buf.Length+$size)
      $buf.CopyTo($padded,0)
      [BitConverter]::GetBytes([int]($padded.Length-8)).CopyTo($padded,4)
      [BitConverter]::GetBytes([int]($padded.Length-44)).CopyTo($padded,40)
      $next=Join-Path $folder ('loops\'+$name+'.wav')
      if($Mode -eq 'Apply'){
        [void][IO.Directory]::CreateDirectory((Split-Path $next))
        [IO.File]::WriteAllBytes($next,$padded)
      }
      if($Mode -eq 'Apply'){$buf=[IO.File]::ReadAllBytes($next)}
   }
   if($buf.Length -lt 128 -or [Text.Encoding]::ASCII.GetString($buf,0,4) -ne 'RIFF' -or [BitConverter]::ToInt16($buf,20) -ne 1){throw "Invalid PCM $next"}
  }
  [pscustomobject]@{Path=$rel;Event=$name;Old=$value;Kind=$kind;Next=$next}
 }
})
$active=@($rows|Where-Object Next)
$missing=@($active|Where-Object {$_.Old -ne $_.Next})
$unmapped=@($rows|Where-Object {$_.Old -and !$_.Next})
"Current $current | mapped $($active.Count) | differences $($missing.Count) | unchanged $($unmapped.Count) | silent $(@($rows|Where-Object {!$_.Old}).Count)"
if($unmapped.Count){$unmapped.Event}
if($Mode -ne 'Apply'){return}
[void][IO.Directory]::CreateDirectory((Split-Path $save -Parent))
if(!(Test-Path -LiteralPath $save)){
 if($current -eq $scheme){throw 'Backup missing'}
 [pscustomobject]@{Previous=$current;Rows=$rows}|ConvertTo-Json -Depth 5|Set-Content -LiteralPath $save -Encoding utf8
}
$original=Get-Content -Raw -LiteralPath $save|ConvertFrom-Json
try{
 Set-WinDisValue "$base\Names\$scheme" 'WinDis' String
 foreach($rec in $rows){
  $v=if($rec.Next){$rec.Next}else{$rec.Old}
  Set-WinDisValue ($rec.Path+'\'+$scheme) $v $rec.Kind
  if($rec.Next){Set-WinDisValue ($rec.Path+'\.Current') $v String}
 }
 $key.SetValue('',$scheme)
 Broadcast-WinDisSounds
}catch{Undo-WinDisTheme $original;throw}
