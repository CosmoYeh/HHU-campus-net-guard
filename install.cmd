@echo off
setlocal

net session >nul 2>&1
if not "%errorlevel%"=="0" (
    powershell.exe -NoProfile -ExecutionPolicy Bypass -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
    exit /b
)

powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0deploy-core.ps1"
if errorlevel 1 (
    echo.
    echo Deployment failed. See the message above.
    pause
    exit /b 1
)

echo.
echo Setup completed.
pause
exit /b 0
