@echo off
setlocal
title Build ACE Disk Monitor EXE
echo ============================================================
echo   ACE Disk Monitor - build script
echo ============================================================
echo.

set "CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
    echo [ERROR] csc.exe ^(.NET Framework 4.x compiler^) was not found.
    echo         Please make sure .NET Framework 4.x is installed.
    pause
    exit /b 1
)

if not exist "%~dp0ace-monitor.ico" (
    where python >nul 2>nul && python "%~dp0make-icon.py"
)

echo [1/2] Compiler: %CSC%
echo [2/2] Compiling...
echo.

if exist "%~dp0ace-monitor.ico" (
    "%CSC%" /nologo /target:winexe /optimize+ /win32icon:"%~dp0ace-monitor.ico" /out:"%~dp0ACE-Disk-Monitor.exe" /reference:System.Management.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll "%~dp0ace-monitor.cs"
) else (
    "%CSC%" /nologo /target:winexe /optimize+ /out:"%~dp0ACE-Disk-Monitor.exe" /reference:System.Management.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll "%~dp0ace-monitor.cs"
)

if errorlevel 1 (
    echo.
    echo [FAILED] Compilation failed. Check the error messages above.
    pause
    exit /b 1
)

echo.
echo ============================================================
echo   Build succeeded!
echo   Output: %~dp0ACE-Disk-Monitor.exe
echo ============================================================
echo.
echo Double-click ACE-Disk-Monitor.exe to run (no console window).
echo.
pause
endlocal
