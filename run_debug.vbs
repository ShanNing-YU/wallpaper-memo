Set sh = CreateObject("WScript.Shell")
Set fso = CreateObject("Scripting.FileSystemObject")
dir = fso.GetParentFolderName(WScript.ScriptFullName)
sh.Run "cmd /c set PATH=" & dir & "\runtime\node-v22.23.5-win-x64;%PATH% && cd /d """ & dir & """ && node_modules\.bin\electron.cmd --remote-debugging-port=9333 .", 0, False
