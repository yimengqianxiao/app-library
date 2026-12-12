# Downloads the WebView2 SDK DLLs used to build AppLibrary.
# Only the three files the build needs are copied into vendor/.
$ErrorActionPreference = 'Stop'

$version = '1.0.2210.55'
$root = Split-Path -Parent $PSScriptRoot
$vendor = Join-Path $root 'vendor'
$tmp = Join-Path $env:TEMP ('applibrary-wv2-' + [Guid]::NewGuid().ToString('N'))
$pkg = Join-Path $tmp 'pkg'
$zip = Join-Path $tmp 'webview2.zip'

try {
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    New-Item -ItemType Directory -Force -Path $vendor, $tmp | Out-Null

    $url = "https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$version/microsoft.web.webview2.$version.nupkg"
    Write-Host "Downloading WebView2 SDK $version ..."
    $downloaded = $false
    for ($i = 1; $i -le 3 -and -not $downloaded; $i++) {
        try {
            Invoke-WebRequest -Uri $url -OutFile $zip -UseBasicParsing -TimeoutSec 120
            $downloaded = $true
        }
        catch {
            if ($i -eq 3) { throw }
            Write-Host "Download failed, retrying ($i/3) ..."
            Start-Sleep -Seconds 2
        }
    }
    Expand-Archive -Path $zip -DestinationPath $pkg -Force

    $files = @(
        @('lib/net45/Microsoft.Web.WebView2.Core.dll', 'Microsoft.Web.WebView2.Core.dll'),
        @('lib/net45/Microsoft.Web.WebView2.WinForms.dll', 'Microsoft.Web.WebView2.WinForms.dll'),
        @('runtimes/win-x64/native/WebView2Loader.dll', 'WebView2Loader.dll')
    )
    foreach ($pair in $files) {
        $src = Join-Path $pkg $pair[0]
        if (-not (Test-Path $src)) { throw "Missing from package: $($pair[0])" }
        Copy-Item $src (Join-Path $vendor $pair[1]) -Force
    }

    Write-Host "vendor/ ready"
}
finally {
    Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue
}
