@echo off
setlocal
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (echo .NET Framework C# compiler was not found.& exit /b 1)
"%CSC%" /nologo /codepage:65001 /target:winexe /out:"%~dp0DuetSetup.exe" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll "%~dp0Installer.cs"
if errorlevel 1 exit /b 1
echo Built GUI installer. Do not commit DuetSetup.exe.
