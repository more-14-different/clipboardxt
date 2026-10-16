@echo off
setlocal
cd /d "%~dp0"
echo ============================================================
echo ClipboardX Debug Scheduled Task Setup
echo ============================================================
echo.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Register-ClipboardXTask.ps1"
set "exitCode=%ERRORLEVEL%"
echo.
pause
exit /b %exitCode%
