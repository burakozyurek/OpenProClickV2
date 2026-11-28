Set WshShell = CreateObject("WScript.Shell")
Set FSO = CreateObject("Scripting.FileSystemObject")
DirPath = FSO.GetParentFolderName(WScript.ScriptFullName)
WshShell.Run """" & DirPath & "\RazerProClickV2Tray.exe"" --tray", 1, False
