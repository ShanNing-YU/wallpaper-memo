' 启动桌面备忘录：直接运行 Electron（npm install 后 node_modules 里有官方签名 exe，无需 Node 在 PATH）
' 数据与日志自动生成在本目录 data/ 下，整个文件夹可随意拷贝
Set sh = CreateObject("WScript.Shell")
Set fso = CreateObject("Scripting.FileSystemObject")
dir = fso.GetParentFolderName(WScript.ScriptFullName)
sh.CurrentDirectory = dir
sh.Run """" & dir & "\node_modules\electron\dist\electron.exe"" .", 0, False
