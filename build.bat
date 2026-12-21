@echo off
rem Builds the launcher with the C# compiler that ships with Windows. No SDK needed.
setlocal
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist out mkdir out
"%CSC%" /nologo /target:winexe /optimize+ /win32icon:assets\clashpoint.ico /out:out\ClashPointGames-Launcher.exe ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:System.Security.dll ^
  /resource:catalog.json,catalog.json /resource:assets\logo.png,logo.png src\*.cs
if errorlevel 1 (echo Build failed. & exit /b 1)
echo Built out\ClashPointGames-Launcher.exe
