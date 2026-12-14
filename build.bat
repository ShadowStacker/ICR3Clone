@echo off
rem Builds ICR3Clone.exe with the C# compiler that ships with Windows (.NET Framework 4).
rem Double-click to build. "build.bat nopause" is used by the automatic GitHub build.
setlocal
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
"%CSC%" /nologo /target:winexe /optimize+ /out:ICR3Clone.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll src\R3Proto.cs src\R3Memory.cs src\MainForm.cs
set RESULT=%ERRORLEVEL%
if %RESULT%==0 (echo Built ICR3Clone.exe) else (echo BUILD FAILED)
if "%1"=="" pause
exit /b %RESULT%
