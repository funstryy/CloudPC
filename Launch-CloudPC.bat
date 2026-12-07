@echo off
title CloudPC Host Launcher

:: Request Administrator privileges automatically so Hyper-V & GPU-PV work
net session >nul 2>&1
if %errorlevel% neq 0 (
    echo Requesting Administrator privileges for CloudPC Host...
    powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
    exit /b
)

cd /d "%~dp0"
echo Starting CloudPC Host Server on http://localhost:4780 ...
start "" /b node server.js

:: Wait briefly for server to listen, then open in clean app window
timeout /t 2 /nobreak >nul
where msedge >nul 2>&1
if %errorlevel%==0 (
    start "" msedge --app=http://localhost:4780
) else (
    start "" http://localhost:4780
)

echo.
echo CloudPC Host is running! Keep this window open while managing VMs.
echo (Your Cloud PCs keep running headlessly even if you close the UI.)
echo Press Ctrl+C to stop the CloudPC Host web dashboard.
pause >nul
