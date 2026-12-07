@echo off
title CloudPC Host - 1-Click Installer
net session >nul 2>&1
if %errorlevel% neq 0 (
    echo Requesting Administrator privileges to install CloudPC Host...
    powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
    exit /b
)
powershell -NoExit -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\install-host.ps1"
