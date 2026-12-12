# Third-party components

AppLibrary is MIT licensed. The following components are included in or used by
the build, under their own licenses. Full license texts are in [`LICENSES/`](LICENSES/).

## Microsoft WebView2 SDK

- Files: `Microsoft.Web.WebView2.Core.dll`, `Microsoft.Web.WebView2.WinForms.dll`,
  `WebView2Loader.dll`
- Source: NuGet package `Microsoft.Web.WebView2` 1.0.2210.55
- License: Microsoft Software License Terms (redistributable with an application)
- Not vendored in this repository; `fetch-vendor.bat` downloads it at build time.

## anime.js 5.0.1

- File: `web/libs/anime.umd.min.js`
- License: MIT (`LICENSES/MIT-animejs.txt`)
- Copyright: Julian Garnier
- https://animejs.com

## Motion

- File: `web/libs/motion.js`
- License: MIT (`LICENSES/MIT-motion.txt`)
- Copyright: Framer B.V.
- https://motion.dev

## Ionicons 8.1.1

- Files: `web/assets/icons/*-outline.svg` and the Ionicons subset inlined in `web/index.html`
- License: MIT (`LICENSES/MIT-ionicons.txt`, also `web/assets/icons/LICENSE`)
- Copyright: Ionic (http://ionic.io/)
- https://ionic.io/ionicons

## Material Symbols Rounded

- Files: the Material Symbols subset inlined in `web/index.html` and
  `web/assets/icons/*.svg` (filled rounded set)
- License: Apache License 2.0 (`LICENSES/Apache-2.0.txt`)
- Copyright: Google LLC
- https://fonts.google.com/icons

## Microsoft .NET Framework

- Runtime dependency, not redistributed.
- The build uses the `csc.exe` that ships with .NET Framework 4.x.
