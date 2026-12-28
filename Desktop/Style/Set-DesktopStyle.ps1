[CmdletBinding()]
param(
 [ValidateSet('DryRun','Test','Apply','Restore')][string]$Mode='DryRun',
 [ValidateRange(32,128)][int]$IconPixels=80,
 [ValidateRange(9,14)][int]$FontPoints=11,
 [ValidateRange(400,700)][int]$Weight=500,
 [string]$BackupPath=(Join-Path $PSScriptRoot 'original-style.json')
)
$ErrorActionPreference='Stop'
if(-not ('WinDis.IconStyle' -as [type])) {
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
using System.ComponentModel;
namespace WinDis{
 public static class IconStyle{
 [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
 public struct LOGFONT {
  public int lfHeight,lfWidth,lfEscapement,lfOrientation,lfWeight;
  public byte lfItalic,lfUnderline,lfStrikeOut,lfCharSet,lfOutPrecision,lfClipPrecision,lfQuality,lfPitchAndFamily;
  [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string lfFaceName;
 }
 [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
 public struct ICONMETRICS {
  public uint cbSize;
  public int iHorzSpacing,iVertSpacing,iTitleWrap;
  public LOGFONT lfFont;
 }
 [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true,EntryPoint="SystemParametersInfoW")]
 static extern bool SPI(uint action,uint param, ref ICONMETRICS data,uint flags);
 [DllImport("user32.dll")] static extern uint GetDpiForSystem();
 public static ICONMETRICS Read(){
  ICONMETRICS x=new ICONMETRICS(); x.cbSize=(uint)Marshal.SizeOf(typeof(ICONMETRICS));
  if(!SPI(0x2d,x.cbSize,ref x,0))throw new Win32Exception(Marshal.GetLastWin32Error());
  return x;
 }
 public static void Write(ICONMETRICS x){
  x.cbSize=(uint)Marshal.SizeOf(typeof(ICONMETRICS));
  if(!SPI(0x2e,x.cbSize,ref x,3))throw new Win32Exception(Marshal.GetLastWin32Error());
 }
 public static ICONMETRICS Plan(ICONMETRICS x,int icon,int points,int weight,string font){
  uint dpi=96;try{dpi=GetDpiForSystem();if(dpi==0)dpi=96;}catch(EntryPointNotFoundException){}
  int h=(int)Math.Round(points*dpi/72.0);
  x.iHorzSpacing=Math.Max(x.iHorzSpacing,icon+(int)Math.Round(34*dpi/96.0));
  x.iVertSpacing=Math.Max(x.iVertSpacing,icon+(int)Math.Round(50*dpi/96.0));
  x.iTitleWrap=1;
  x.lfFont.lfHeight=-h;
  x.lfFont.lfWidth=0;
  x.lfFont.lfWeight=weight;
  x.lfFont.lfEscapement=0;
  x.lfFont.lfOrientation=0;
  x.lfFont.lfItalic=0;
  x.lfFont.lfUnderline=0;
  x.lfFont.lfStrikeOut=0;
  x.lfFont.lfQuality=5; // ClearType quality; system may choose fallback according to font settings
  x.lfFont.lfFaceName=font;
  return x;
 }
 public static string Encode(ICONMETRICS x){
  int size=Marshal.SizeOf(typeof(ICONMETRICS));IntPtr p=Marshal.AllocHGlobal(size);
  try{byte[] bytes=new byte[size];Marshal.Copy(bytes,0,p,size);Marshal.StructureToPtr(x,p,false);Marshal.Copy(p,bytes,0,size);return Convert.ToBase64String(bytes);}finally{Marshal.FreeHGlobal(p);}
 }
 public static ICONMETRICS Decode(string text){
  byte[] bytes=Convert.FromBase64String(text);int size=Marshal.SizeOf(typeof(ICONMETRICS));
  if(bytes.Length!=size)throw new ArgumentException("Invalid icon metrics backup");
  IntPtr p=Marshal.AllocHGlobal(size);
  try{Marshal.Copy(bytes,0,p,size);return (ICONMETRICS)Marshal.PtrToStructure(p,typeof(ICONMETRICS));}finally{Marshal.FreeHGlobal(p);}
 }
 public static bool Same(ICONMETRICS a, ICONMETRICS b){return Encode(a)==Encode(b);}
 }
}
"@
}
function Get-DesktopView {
 $win=(New-Object -ComObject Shell.Application).Windows()
 # SWC_DESKTOP = 8; SWFO_NEEDDISPATCH = 1. This is Desktop only.
 $handle=0
 $browser=$win.FindWindowSW(0,0,8,[ref]$handle,1)
 if(-not $browser){throw 'Desktop folder view unavailable; no settings changed.'}
 $view=$browser.Document
 if(-not $view -or $view.IconSize -le 0){throw 'Desktop icon size unavailable; no settings changed.'}
 return ,$view
}
function Select-TitleFont {
 # Use Segoe UI, the stock native family; use Variable only if discoverable by GDI.
 Add-Type -AssemblyName System.Drawing
 $fonts=New-Object System.Drawing.Text.InstalledFontCollection
 try {
  if($fonts.Families.Name -contains 'Segoe UI Variable'){'Segoe UI Variable'}
  elseif($fonts.Families.Name -contains 'Segoe UI'){'Segoe UI'}
  else{throw 'Segoe UI not installed; refusing arbitrary font substitution.'}
 }finally{$fonts.Dispose()}
}
function Format-Style($metrics,$pixels,$viewMode){
 [pscustomobject]@{
  DesktopIconPixels=[int]$pixels; DesktopViewMode=[int]$viewMode
  HorizontalSpacing=$metrics.iHorzSpacing; VerticalSpacing=$metrics.iVertSpacing; WrapLabels=$metrics.iTitleWrap
  FontFace=$metrics.lfFont.lfFaceName; FontHeight=$metrics.lfFont.lfHeight; FontWeight=$metrics.lfFont.lfWeight
 }
}
$desktop=Get-DesktopView
$initial=[WinDis.IconStyle]::Read()
$initialPixels=[int]$desktop.IconSize
$initialViewMode=[int]$desktop.CurrentViewMode
if($Mode -ne 'Restore'){$target=[WinDis.IconStyle]::Plan($initial,$IconPixels,$FontPoints,$Weight,(Select-TitleFont))}
if($Mode -in 'DryRun','Test'){
 $roundtrip=[WinDis.IconStyle]::Decode([WinDis.IconStyle]::Encode($initial))
 if(-not [WinDis.IconStyle]::Same($initial,$roundtrip)){throw 'Backup roundtrip failed'}
 if($target.iHorzSpacing -lt $IconPixels -or $target.iVertSpacing -lt $IconPixels){throw 'Spacing test failed'}
 [pscustomobject]@{Mode=$Mode;Mutations=0;BackupRoundTrip='PASS';Current=(Format-Style $initial $initialPixels $initialViewMode);Target=(Format-Style $target $IconPixels $initialViewMode)} | ConvertTo-Json -Depth 6
 return
}
if($Mode -eq 'Restore'){
 if(-not (Test-Path -LiteralPath $BackupPath)){throw "No original backup at $BackupPath"}
 $saved=Get-Content -LiteralPath $BackupPath -Raw | ConvertFrom-Json
 if($saved.Schema -ne 1 -or $saved.User -ne [System.Security.Principal.WindowsIdentity]::GetCurrent().User.Value){throw 'Backup schema/user mismatch'}
 $original=[WinDis.IconStyle]::Decode($saved.IconMetrics)
 [WinDis.IconStyle]::Write($original)
 $desktop=Get-DesktopView
 if($desktop.CurrentViewMode -ne $saved.ViewMode){$desktop.CurrentViewMode=[uint32]$saved.ViewMode}
 $desktop.IconSize=[int]$saved.IconSize
 Start-Sleep -Milliseconds 500
 $desktop=Get-DesktopView;$live=[WinDis.IconStyle]::Read()
 $matches=[WinDis.IconStyle]::Same($live,$original) -and [int]$desktop.IconSize -eq [int]$saved.IconSize -and [int]$desktop.CurrentViewMode -eq [int]$saved.ViewMode
 [pscustomobject]@{Mode='Restore';ExactMatch=$matches;Current=(Format-Style $live $desktop.IconSize $desktop.CurrentViewMode);Backup=$BackupPath}|ConvertTo-Json -Depth 5
 if(-not $matches){throw 'Windows normalized one or more original values; actual readout shown above'}
 return
}
if(-not (Test-Path -LiteralPath $BackupPath)){
 $backup=[pscustomobject]@{Schema=1;User=[System.Security.Principal.WindowsIdentity]::GetCurrent().User.Value;Captured=(Get-Date).ToString('o');IconMetrics=[WinDis.IconStyle]::Encode($initial);IconSize=$initialPixels;ViewMode=$initialViewMode;Readable=(Format-Style $initial $initialPixels $initialViewMode)}
 $json=$backup | ConvertTo-Json -Depth 6
 # Never overwrite the original snapshot, even after successive applies.
 $file=[System.IO.File]::Open($BackupPath,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
 try{$writer=[IO.StreamWriter]::new($file,[Text.UTF8Encoding]::new($false));try{$writer.Write($json);$writer.Flush()}finally{$writer.Dispose()}}finally{$file.Dispose()}
}else{
 $saved=Get-Content -LiteralPath $BackupPath -Raw | ConvertFrom-Json
 if($saved.Schema -ne 1 -or $saved.User -ne [System.Security.Principal.WindowsIdentity]::GetCurrent().User.Value){throw 'Backup schema/user mismatch'}
 [void][WinDis.IconStyle]::Decode($saved.IconMetrics)
}
try{
 [WinDis.IconStyle]::Write($target)
 $desktop=Get-DesktopView
 $desktop.IconSize=$IconPixels
 Start-Sleep -Milliseconds 500
 $desktop=Get-DesktopView;$live=[WinDis.IconStyle]::Read()
 if([Math]::Abs([int]$desktop.IconSize-$IconPixels) -gt 1){throw "Desktop view reported unexpected size $($desktop.IconSize)"}
 if($live.lfFont.lfFaceName -ne $target.lfFont.lfFaceName -or $live.lfFont.lfHeight -ne $target.lfFont.lfHeight -or $live.lfFont.lfWeight -ne $target.lfFont.lfWeight){throw 'Windows did not retain requested font parameters'}
 [pscustomobject]@{Mode='Apply';Current=(Format-Style $live $desktop.IconSize $desktop.CurrentViewMode);Backup=$BackupPath} | ConvertTo-Json -Depth 5
}catch{
 $failure=$_
 # Roll back THIS attempt, not the first snapshot, if any step failed.
 [WinDis.IconStyle]::Write($initial)
 $desktop=Get-DesktopView
 if($desktop.CurrentViewMode -ne $initialViewMode){$desktop.CurrentViewMode=[uint32]$initialViewMode}
 $desktop.IconSize=$initialPixels
 throw $failure
}
