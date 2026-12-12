@echo off
setlocal
pushd "%~dp0"

set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe

if not exist "vendor\Microsoft.Web.WebView2.Core.dll" (
    call "%~dp0fetch-vendor.bat"
    if errorlevel 1 (
        popd
        exit /b 1
    )
)

copy /y vendor\Microsoft.Web.WebView2.Core.dll . >nul
copy /y vendor\Microsoft.Web.WebView2.WinForms.dll . >nul
copy /y vendor\WebView2Loader.dll . >nul

"%CSC%" /nologo /target:winexe /platform:x64 /codepage:65001 /optimize+ ^
    /win32icon:app.ico /win32manifest:app.manifest ^
    /out:AppLibrary.exe ^
    /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:Microsoft.CSharp.dll ^
    /r:Microsoft.Web.WebView2.Core.dll /r:Microsoft.Web.WebView2.WinForms.dll ^
    AppLibrary.cs

if errorlevel 1 (
    echo BUILD FAILED
    popd
    exit /b 1
)
echo built AppLibrary.exe
popd
