@echo off
rem Build Wallpaper Memo (WPF) with the compiler built into Windows. No installs needed.
set FX=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
set WPF=%FX%\WPF
"%FX%\csc.exe" /nologo /target:winexe /platform:anycpu /optimize+ /unsafe /out:Memo.exe ^
  /r:"%WPF%\PresentationCore.dll" ^
  /r:"%WPF%\PresentationFramework.dll" ^
  /r:"%WPF%\WindowsBase.dll" ^
  /r:"%FX%\System.Xaml.dll" ^
  /r:"%FX%\System.Web.Extensions.dll" ^
  /r:"%FX%\System.Windows.Forms.dll" ^
  /r:"%FX%\System.Drawing.dll" ^
  Program.cs Theme.cs Skin.cs Icons.cs Shell.cs Data.cs Todos.cs Remind.cs Extras.cs Rules.cs Wallpaper.cs Tray.cs PetStage.cs
if errorlevel 1 (echo BUILD FAILED & exit /b 1)
echo BUILD OK -^> Memo.exe
