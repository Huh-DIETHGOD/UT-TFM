@echo off
setlocal
cd /d "%~dp0" || exit /b 1
if exist UT-TFM-Sync.exe goto run
set "fw=%windir%\Microsoft.NET\Framework64\v4.0.30319"
"%fw%\csc.exe" /nologo /win32icon:dragon.ico /target:winexe /platform:x64 /codepage:65001 /out:UT-TFM-Sync.exe /resource:industrial.jpg /resource:maps.json /resource:../data/tasks.json,tasks.json /resource:../data/sync.json,sync.json /resource:hazards.json /resource:license.txt /reference:"%fw%\WPF\PresentationFramework.dll" /reference:"%fw%\WPF\PresentationCore.dll" /reference:"%fw%\WPF\WindowsBase.dll" /reference:System.Xaml.dll /reference:System.Web.Extensions.dll /reference:System.Windows.Forms.dll /reference:System.Drawing.dll Overlay.cs
if errorlevel 1 (
  echo Build failed. Check .NET Framework 4.8 and extract all files first.
  pause
  exit /b 1
)
:run
start "" "%~dp0UT-TFM-Sync.exe"
