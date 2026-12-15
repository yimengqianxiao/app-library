# AppLibrary

[简体中文](README.zh-CN.md) · English

A full-screen Launchpad for Windows that treats **a folder of shortcuts as your app library**. Developed collaboratively with Claude Code and DeepSeek.

Your shortcuts live in a real folder you can sync or back up, and you decide what goes in it. Nothing is discovered behind your back. The UI is plain HTML/CSS/JS running in WebView2; a small C# WinForms host does scanning, icon extraction, hotkeys, tray and window management. Freeing up your desktop space, it gives your Windows a macOS-like experience.

![A clean Windows desktop with only the AppLibrary icon](docs/desktop-clean.jpg)

*The desktop is just the wallpaper and one icon — every app lives in one shortcut folder.*

![AppLibrary with development tools and games](docs/app-demo-en.png)

*Folders, apps and games, all launched from one vault.*

> **Status:** personal project published as source. It is opinionated and not a general-purpose product. Issues and PRs may go unanswered. Releases are published as `AppLibrary-v<version>-win-x64.zip`; the UI supports Chinese and English. See [FEATURES.en.md](FEATURES.en.md) for an English design summary and [FEATURES.md](FEATURES.md) for the full design log (Chinese).

## Quick start (30 seconds)

1. **Download** the latest `AppLibrary-v*-win-x64.zip` from the [Releases](../../releases) page and extract it anywhere. (Or build from source — see [Build](#build).)
2. **Run `AppLibrary.exe`.** The first-run wizard lets you pick the language and shortcut vault folder, and optionally also show Start Menu apps, show Desktop shortcuts, add a desktop shortcut, enable the Explorer menu, start with Windows, capture a desktop backdrop (off by default), and record a global hotkey.
3. **Add apps:** drag files or folders from Explorer straight into the window (they are copied into the vault; originals stay untouched), or drop `.lnk` / `.url` files into the vault folder, or use the toolbar buttons. Then drag tiles to arrange them.

![Dragging an app onto a folder center to group it](docs/drag-group-en.gif)

![Reordering tiles by dragging to another tile's edge](docs/drag-reorder-en.gif)

![Dragging an app from inside a folder to the top bar to move it out](docs/drag-out-en.gif)

*Drop on a folder center to group, between tiles or on edges to reorder, and drag to the top bar to move out of a folder.*

## Why another launcher

Most launchers scan everything and show everything. This one makes three different bets:

- **The vault is a real folder.** The folder you pick on first run *is* the library. Subfolders are folders in the UI. Back it up, sync it, inspect it in Explorer — no database to migrate.
- **You decide what is in it.** No automatic discovery. Start Menu scanning and extra folders are opt-in (checkboxes in the wizard, or in Settings).
- **Hiding is non-destructive.** "Hide from library" only writes an entry to the config; it never deletes the shortcut. Hiding, moves, grouping, renames and imports all offer Undo, and every hidden item can be restored from Settings.

Also included: Steam cover art for Steam shortcuts, 256px icon extraction, icon caching, an optional blurred desktop backdrop (local only, opt-in), a global hotkey with tray icon, and a launch animation.

## Features

- Full-screen or 1280×800 window, switchable at runtime
- Categories: All / Apps / Web / Scripts / Projects
- Search over names, paths and custom aliases, with fuzzy subsequence matching and pinyin initials/phrase support for Chinese names (e.g. `wx` finds 微信 / WeChat; `vsc` finds Visual Studio Code). Set an alias per entry from the right-click menu.
- Phone-style folders backed by real directories; drag a tile onto a folder center to group (vault files move on disk; external entries are copied into the vault as shortcuts, originals untouched)
- Drag-to-reorder anywhere: reorder loose tiles and folders together, reorder inside folders, move tiles out of a folder onto the breadcrumb or the "Move out" drop zone at the top
- Drop files/folders from Explorer anywhere in the window to import them into the vault root, or onto a folder tile to import into that folder; an overlay shows what will happen, originals are never modified
- Right-click a tile: open, reveal in Explorer, set alias, move out of folder, hide from library
- Auto-group suggestions: keyword rules create folders such as Games, Design & Photo, Network, Development, AI Tools, Media, Office & Study, System. A prompt/badge appears when grouping is possible; review and uncheck groups before applying, then Undo if needed.
- Right-click any file or folder in Explorer → "Create shortcut in AppLibrary" (HKCU, no admin; can be toggled in Settings)
- Global launch hotkey owned by the app (`RegisterHotKey`) with conflict detection, plus a tray icon (hide to tray, click to reopen), `--tray` startup, start with Windows, and single-instance activation
- Hidden-item list with restore / restore all
- Settings: display mode, interface language, global hotkey, autostart/tray, backdrop opt-in, Explorer integration, change vault location (optionally moving files), manage scan folders (add / remove / enable / disable), open vault folder, open logs folder, run the quick tour, version display, restart, hidden items
- First-run wizard, empty-state actions (Import from Start Menu / Add files / Open vault folder), and a 4-step quick tour that can be reopened from the `?` toolbar button or Settings
- Local logs for scan/import/config/hotkey failures; failures are surfaced as toasts/messages and logs can be opened from Settings
- Single instance; virtual-desktop aware
- UI served over `file://` (about 90 ms here, versus ~2 s for a virtual host)

## Requirements

- Windows 10 or 11, x64
- .NET Framework 4.8 (included in Windows 10/11)
- WebView2 Runtime (included with Windows 11 and current Edge; otherwise install the Evergreen Runtime)
- No administrator rights required

## Install from a release

Download `AppLibrary-v<version>-win-x64.zip` from Releases and extract it to a folder you can write to (for example `D:\Apps\AppLibrary`). The zip contains `AppLibrary.exe`, the three WebView2 DLLs, `web/`, docs and license files. Run `AppLibrary.exe`; no installer is required.

By default config is stored in `%APPDATA%\AppLibrary` and local data in `%LOCALAPPDATA%\AppLibrary`, so the program folder can be read-only. For a portable copy, put `library.cfg` next to the exe (or create an empty `portable.txt` there, or pass `--portable`); then config, cache, logs and the optional backdrop stay beside the exe.

## Build

```bat
fetch-vendor.bat
build.bat
```

`fetch-vendor.bat` downloads the WebView2 SDK (`Microsoft.Web.WebView2` 1.0.2210.55) from NuGet and copies the three DLLs the build needs into `vendor/`. `vendor/` is gitignored, so a fresh clone only needs the network once.

`build.bat` compiles `AppLibrary.cs` with the C# compiler that ships with .NET Framework (`csc.exe`), targeting x64. No Visual Studio or MSBuild required. The result is `AppLibrary.exe` plus three WebView2 DLLs in the repository root.

If NuGet is unreachable, download the package manually from
<https://www.nuget.org/packages/Microsoft.Web.WebView2/1.0.2210.55> and copy:

| From the package | To |
|---|---|
| `lib/net45/Microsoft.Web.WebView2.Core.dll` | `vendor/` |
| `lib/net45/Microsoft.Web.WebView2.WinForms.dll` | `vendor/` |
| `runtimes/win-x64/native/WebView2Loader.dll` | `vendor/` |

## Package a release

```bat
package.bat
```

`package.bat` runs `build.bat`, then `tools\package.ps1` creates `dist\AppLibrary-v<version>-win-x64.zip` using the value in `VERSION` and excludes user/runtime files. GitHub Actions workflow [`.github/workflows/release.yml`](.github/workflows/release.yml) builds the same zip on `windows-latest` and publishes it when you push a `v*` tag:

```bat
git tag v1.1.0
git push origin v1.1.0
```

The workflow checks that `VERSION` matches the tag. Bump `VERSION` before tagging.

## First run

On first launch the setup wizard asks for:

- Interface language (follow system / 简体中文 / English)
- Shortcut vault folder (default `Documents\Shortcuts`)
- Optional: also scan Start Menu apps, also scan Desktop shortcuts
- Optional: create a desktop shortcut, add the Explorer right-click menu item
- Optional: start with Windows (stays in the tray), record a global hotkey
- Optional: use a blurred desktop snapshot as backdrop (unchecked by default; local only)

It creates the vault folder and writes the config to `%APPDATA%\AppLibrary\library.cfg` (or next to the exe in portable mode):

```ini
vault=C:\Users\<you>\Documents\Shortcuts|2
display=fullscreen
language=auto
hotkey=0
backdrop=solid
autostart=0
tray=0
explorermenu=1
```

Everything can be changed later in Settings. To also show Start Menu programs or another folder without the wizard, add the opt-in lines from [library.cfg.example](library.cfg.example) or use Settings → Scan folders.

### Empty library

When the vault has no items, the empty state offers **Import from Start Menu**, **Add files**, and **Open vault folder**. You can also drop `.lnk` / `.url` files or any files/folders into the window.

## Using it

- **Group:** drag a tile onto the center of a folder tile. The folder highlights; release to move it in.
- **Reorder:** drag a tile between other tiles or onto their left/right edge; other tiles animate out of the way. The order is saved automatically.
- **Move out:** open a folder and drag a tile to the breadcrumb or the "Drop here to move out" bar at the top.
- **Import from Explorer:** drag files or folders from Explorer anywhere into the window. Dropping on a folder tile imports into that folder; dropping elsewhere imports into the vault root. `.lnk` / `.url` files are copied; other files and folders get a shortcut created in the vault. Originals are untouched, duplicates are skipped.
- **Undo:** move, group, rename, auto-group, hide and import operations show a toast with an Undo button.
- **Aliases:** right-click a tile → Set alias. The alias appears under the tile and is searchable.
- **Tour:** click `?` in the toolbar, or Settings → Quick tour.

## Configuration

Each line is `key=value`. Scan roots use `path|maxDepth`. Prefix a root key with `!` (e.g. `!root=...`) to disable it without removing the line.

| Key | Meaning |
|---|---|
| `vault=<path>\|2` | Shortcut vault. Subfolders become folders. Drag-to-folder moves real files. Cannot be disabled; change it via Settings → Change vault location. |
| `programs=<start menu>\|6` | Optional. Start-menu shortcuts; installers, uninstallers, help and update entries are filtered out. |
| `root=<dir>\|N` | Optional. Generic scan root; every matching file becomes an entry. |
| `file=<path>` | Add a single file explicitly. |
| `hidden=<path>` | Library-only hide list. Never touches the file. |
| `alias=<path>\|text` | Custom search alias for an entry. |
| `display=fullscreen\|window` | Startup display mode. |
| `language=auto\|zh\|en` | UI language. `auto` follows the Windows UI language. |
| `hotkey=<word>` | Global hotkey word (low byte VK, high byte modifiers: 1 Shift, 2 Ctrl, 4 Alt). `0` = none. |
| `backdrop=solid\|desktop` | `solid` (default) or an opt-in blurred local desktop snapshot. Turning it off deletes the local snapshot. |
| `autostart=1\|0` | Start with Windows (via HKCU Run, launched with `--tray`). |
| `tray=1\|0` | Keep running in the tray when the window is closed. |
| `explorermenu=1\|0` | Explorer right-click menu integration (HKCU). |

Environment variables are **not** expanded; write absolute paths.

### Where data is stored

| Data | Default location | Portable mode |
|---|---|---|
| Config (`library.cfg`) | `%APPDATA%\AppLibrary\library.cfg` | next to `AppLibrary.exe` |
| Icon cache / layout | `%LOCALAPPDATA%\AppLibrary\library.cache.txt`, `layout.txt` | same as config |
| Logs (`scan.log`, `add.log`, `app.log`, `scan_dump.txt`) | `%LOCALAPPDATA%\AppLibrary\logs\` | `logs\` beside the exe |
| Optional desktop backdrop (`backdrop.jpg`) | `%LOCALAPPDATA%\AppLibrary\backdrop.jpg` | beside the exe |
| WebView2 user data | `%LOCALAPPDATA%\AppLibrary\WebView2\` | — |

Portable mode is enabled by `library.cfg` next to the exe, `portable.txt` next to the exe, or `--portable`. Override the local data directory with `--data-dir=<path>` or the `APPLIBRARY_DATA_DIR` environment variable. Config saves use a temp file + replace; save errors are logged and surfaced instead of failing silently.

### Privacy

- The desktop backdrop is **off by default** (`backdrop=solid`). It is only captured when you opt in via the wizard or Settings, is stored locally in the data directory, is never uploaded, and is deleted when you turn it off. It is never written into `web/` or the repository.
- Nothing is sent over the network by the app. Scanning happens locally; the only network use is the optional NuGet download during `fetch-vendor.bat` at build time.
- The Explorer context menu, autostart and desktop shortcut are HKCU-only and can be disabled in Settings.

## Language

The UI follows the Windows UI language at startup: Chinese Windows gets Chinese, everything else gets English. You can change it in Settings (takes effect after reload) or in `library.cfg`:

```ini
language=auto   # auto | zh | en
```

For a one-off run, `AppLibrary.exe --lang en` (or `--lang zh`) forces the language without changing the config. The first-run wizard uses the same detection and has its own language selector.

## Command line

```bat
AppLibrary.exe --scan                     :: scan only, writes logs\scan_dump.txt
AppLibrary.exe --test                     :: run in a 1200x760 test window
AppLibrary.exe --icon "<shortcut>" out.png
AppLibrary.exe --add "<path>"             :: add a file/folder to the vault (logs\add.log)
AppLibrary.exe --lang en                  :: force English for this run (en | zh)
AppLibrary.exe --tray                     :: start hidden in the tray
AppLibrary.exe --portable                 :: use config/cache beside the exe
AppLibrary.exe --data-dir="D:\Data\AppLibrary"  :: override local data directory
```

## Keyboard

| Key | Action |
|---|---|
| `Enter` | Open the first result / selected tile |
| `Esc` | Clear search / leave folder / close |
| Arrow keys | Move selection |
| `/` or `Ctrl+F` | Focus search |

## Project layout

```
AppLibrary.cs             host: scanning, icons, WebView2, global hotkey, tray, settings, import/undo
web/                      UI (index.html, app.js, style.css, i18n.js, vendored libs)
web/libs/                 anime.js 5.0.1, Motion (MIT)
web/assets/icons/         Ionicons (MIT) and Material Symbols (Apache-2.0)
tools/fetch-vendor.ps1    downloads WebView2 SDK DLLs into vendor/
tools/package.ps1         builds dist/AppLibrary-v<version>-win-x64.zip
build.bat, package.bat, fetch-vendor.bat
.github/workflows/release.yml
VERSION                   release version, shown in Settings
FEATURES.md               detailed design log (Chinese)
FEATURES.en.md            concise design summary (English)
docs/                     screenshots and drag-demo GIFs
app.ico, app.manifest, LICENSE, THIRD-PARTY.md, LICENSES/
```

## Known limitations

- A plain web shortcut has no local target, so "reveal" selects the `.url` file.
- Window mode is fixed at 1280×800.
- Standard shell icons only; the only high-res special case is Steam cover art.
- First icon extraction on a large library takes a few seconds; launch waits for icons and shows the logo meanwhile.
- The global hotkey needs at least Ctrl/Alt/Shift plus a key and must not be taken by another app; conflicts show a message and keep the previous setting. The app must be running in the tray for the hotkey to work anywhere (enabling a hotkey or autostart turns the tray on).
- The first-run folder picker uses the system folder dialog language.

## License

MIT — see [LICENSE](LICENSE). Third-party components and their licenses are listed in [THIRD-PARTY.md](THIRD-PARTY.md).
