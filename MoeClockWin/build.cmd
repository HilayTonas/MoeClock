@echo off
setlocal
rem Build MoeClockWin with the C# compiler that ships with Windows.
rem No PowerShell, Visual Studio or NuGet packages are required.

set "FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
set "CSC=%FW%\csc.exe"
if exist "%CSC%" goto have_csc
set "FW=%WINDIR%\Microsoft.NET\Framework\v4.0.30319"
set "CSC=%FW%\csc.exe"
:have_csc
if not exist "%CSC%" goto no_csc

set "REF=%ProgramFiles(x86)%\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.0"
set "WPF=%REF%"
if exist "%REF%\PresentationFramework.dll" goto have_refs

rem Fallback for machines without the .NET Framework targeting pack.
set "REF=%FW%"
set "WPF=%FW%\WPF"
:have_refs

"%CSC%" /nologo /noconfig /target:winexe /platform:anycpu /optimize+ /codepage:65001 ^
  /out:"%~dp0MoeClock.exe" "%~dp0MoeClock.cs" ^
  /r:"%REF%\System.dll" ^
  /r:"%REF%\System.Core.dll" ^
  /r:"%WPF%\PresentationFramework.dll" ^
  /r:"%WPF%\PresentationCore.dll" ^
  /r:"%WPF%\WindowsBase.dll" ^
  /r:"%WPF%\System.Xaml.dll" ^
  /r:"%REF%\System.Windows.Forms.dll" ^
  /r:"%REF%\System.Drawing.dll"

if errorlevel 1 goto failed
echo Built: %~dp0MoeClock.exe
exit /b 0

:no_csc
echo .NET Framework 4.x (csc.exe) was not found.
exit /b 1

:failed
echo Build failed.
exit /b 1
