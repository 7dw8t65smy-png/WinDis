Option Explicit
Dim sh,fs,root,args,mode,host,script,tail,rc,pf,win,cached,reader,query,base,proc
Set sh=CreateObject("WScript.Shell")
Set fs=CreateObject("Scripting.FileSystemObject")
root=fs.GetParentFolderName(WScript.ScriptFullName)
Set args=WScript.Arguments
If args.Count<>1 Then WScript.Quit 2
mode=args(0)
Select Case mode
 Case "Start": script=root & "\Start-WinDis.ps1": tail=" -AtLogon"
 Case "Restore": script=root & "\Restore-WinDis.ps1": tail=""
 Case "Status": script=root & "\Desktop\Icons\Set-DesktopMode.ps1": tail=" -Mode Status"
 Case Else: WScript.Quit 2
End Select
pf=sh.ExpandEnvironmentStrings("%ProgramFiles%")
win=sh.ExpandEnvironmentStrings("%WINDIR%")
host=pf & "\PowerShell\7\pwsh.exe"
If Not fs.FileExists(host) Then host=win & "\System32\WindowsPowerShell\v1.0\powershell.exe"
If Not fs.FileExists(host) Then WScript.Quit 3
rc=sh.Run(Quote(host) & " -NoLogo -NoProfile -NonInteractive -File " & Quote(script) & tail,0,True)
If rc<>0 And mode<>"Status" Then MsgBox "WinDis could not finish this action. See the README for recovery steps.",48,"WinDis"
WScript.Quit rc
Function Quote(s)
 Quote=Chr(34) & s & Chr(34)
End Function
