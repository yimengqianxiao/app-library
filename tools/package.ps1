# Builds the Windows release zip from an already-built working tree.
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File tools\package.ps1
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$version = (Get-Content (Join-Path $root 'VERSION') -Raw).Trim()
if (-not $version) { throw 'VERSION is empty' }

$needed = @(
    'AppLibrary.exe',
    'Microsoft.Web.WebView2.Core.dll',
    'Microsoft.Web.WebView2.WinForms.dll',
    'WebView2Loader.dll'
)
foreach ($f in $needed) {
    $p = Join-Path $root $f
    if (-not (Test-Path $p)) { throw "Missing $f. Run build.bat first." }
}

$dist = Join-Path $root 'dist'
$name = "AppLibrary-v$version-win-x64"
$stage = Join-Path $dist $name
$zip = Join-Path $dist "$name.zip"

if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Force -Path $stage | Out-Null

foreach ($f in $needed) {
    Copy-Item (Join-Path $root $f) (Join-Path $stage $f) -Force
}

$dirs = @('web', 'docs', 'LICENSES')
foreach ($d in $dirs) {
    $src = Join-Path $root $d
    if (Test-Path $src) {
        Copy-Item $src (Join-Path $stage $d) -Recurse -Force
    }
}

$files = @(
    'app.ico', 'app.manifest', 'LICENSE', 'THIRD-PARTY.md',
    'README.md', 'README.zh-CN.md', 'FEATURES.md', 'FEATURES.en.md',
    'library.cfg.example', 'VERSION'
)
foreach ($f in $files) {
    $src = Join-Path $root $f
    if (Test-Path $src) { Copy-Item $src (Join-Path $stage $f) -Force }
}

# Never ship local/user runtime files, even if they happen to sit in the tree.
$junkNames = @('library.cfg', 'library.cache.txt', 'layout.txt', 'backdrop.jpg',
               'scan.log', 'add.log', 'app.log', 'scan_dump.txt', 'portable.txt')
Get-ChildItem $stage -Recurse -File | Where-Object {
    $junkNames -contains $_.Name -or $_.Extension -in @('.tmp', '.log')
} | Remove-Item -Force -ErrorAction SilentlyContinue

if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip -CompressionLevel Optimal
Remove-Item $stage -Recurse -Force

$size = [math]::Round((Get-Item $zip).Length / 1MB, 2)
Write-Host "Packaged $zip ($size MB)"
