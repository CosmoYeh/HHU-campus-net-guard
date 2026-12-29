@echo off
setlocal

net session >nul 2>&1
if not "%errorlevel%"=="0" (
    powershell.exe -NoProfile -ExecutionPolicy Bypass -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
    exit /b
)

powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0remove-core.ps1"
if errorlevel 1 (
    echo.
    echo Removal failed. See the message above.
    pause
    exit /b 1
)

echo.
echo Cleanup completed. All installed files, settings, logs, and scheduled tasks were removed.
pause
exit /b 0
