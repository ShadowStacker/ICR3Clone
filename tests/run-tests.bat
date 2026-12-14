@echo off
rem Builds and runs the test suite with the C# compiler that ships with Windows.
setlocal
cd /d "%~dp0\.."
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
"%CSC%" /nologo /out:tests\Tests.exe src\R3Proto.cs src\R3Memory.cs tests\Tests.cs || exit /b 1
tests\Tests.exe
