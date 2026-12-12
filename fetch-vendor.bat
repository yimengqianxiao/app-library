@echo off
setlocal
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\fetch-vendor.ps1"
if errorlevel 1 (
    echo FETCH FAILED
    exit /b 1
)
