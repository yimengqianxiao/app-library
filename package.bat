@echo off
setlocal
pushd "%~dp0"

call build.bat
if errorlevel 1 (
    popd
    exit /b 1
)

powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\package.ps1"
set "RC=%ERRORLEVEL%"
popd
exit /b %RC%
