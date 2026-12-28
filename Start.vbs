Set sh=CreateObject("WScript.Shell")
Set fs=CreateObject("Scripting.FileSystemObject")
root=fs.GetParentFolderName(WScript.ScriptFullName)
sh.Run """" & sh.ExpandEnvironmentStrings("%WINDIR%") & "\System32\wscript.exe"" """ & root & "\Run-WinDis.vbs"" Start",0,False
