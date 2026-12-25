Set fso = CreateObject("Scripting.FileSystemObject")
Set sh = CreateObject("WScript.Shell")
dir = fso.GetParentFolderName(WScript.ScriptFullName)
exePath = fso.BuildPath(dir, "PhoneB.exe")
sh.Run """" & exePath & """ --replace", 0, False
