# AppLibrary

[简体中文](README.zh-CN.md) English

A full-screen Launchpad for Windows that treats **a folder of shortcuts as your app library**.Developed collaboratively with Claude Code and Deepseek.

It was built around one idea: your shortcuts live in a real folder you can sync or back up, and you decide what goes in it. Nothing is discovered behind your back. The UI is plain HTML/CSS/JS running in WebView2; a small C# WinForms host does scanning, icon extraction, hotkeys and window management. Freeing up your desktop space, it gives your Windows a macOS-like experience.

![A clean Windows desktop with only the AppLibrary icon](docs/desktop-clean.jpg)

*The desktop is just the wallpaper and one icon — every app lives in one shortcut folder.*

![AppLibrary with development tools and games](docs/app-demo-en.png)

*Development tools and a few games, all launched from one vault.*

> **Status:** personal project, published as source. It is opinionated and not a general-purpose product. Issues and PRs may go unanswered. The UI supports Chinese and English; it follows the Windows UI language and can be overridden with `language=` in `library.cfg`. See [README.zh-CN.md](README.zh-CN.md) for the Chinese version and [FEATURES.md](FEATURES.md) for a detailed design log (Chinese).

## Why another launcher

Most launchers scan everything and show everything. This one makes three different bets:

- **The vault is a real folder.** The folder you pick on first run *is* the library. Subfolders are folders in the UI. Back it up, sync it, inspect it in Explorer — no database to migrate.
- **You decide what is in it.** No automatic discovery. Start Menu scanning and extra folders are opt-in lines in `library.cfg`.
- **Hiding is non-destructive.** "Hide from library" only writes an entry to the config; it never deletes the shortcut. Undo is available for 5 seconds, and every hidden item can be restored from Settings.

Also included: Steam cover art for Steam shortcuts, 256px icon extraction, icon caching, a glass-like background from a desktop snapshot, and a launch animation.

## Features

- Full-screen or 1280×800 window, switchable at runtime
- Categories: All / Apps / Web / Scripts
- Real-time search over names and paths
- Phone-style folders backed by real directories; drag tiles onto a folder to move the file (external entries are copied in as shortcuts, originals untouched)
- Drag-to-reorder anywhere: reorder loose tiles and folders, reorder inside folders, move tiles out of a folder onto the breadcrumb or the drop zone at the top
- Right-click a tile: open, reveal in Explorer, move out of folder, hide
- Right-click any file or folder in Explorer → "Create shortcut in AppLibrary" (HKCU, no admin)
- Steam library covers (`steam://rungameid/<id>` and `steam.exe -applaunch <id>`)
- Startup hotkey recorded into the desktop shortcut, with conflict detection
- Hidden-item list with restore / restore all
- Single instance; virtual-desktop aware
- UI served over `file://` (about 90 ms here, versus ~2 s for a virtual host)

## Requirements

- Windows 10 or 11, x64
- .NET Framework 4.8 (included in Windows 10/11)
- WebView2 Runtime (included with Windows 11 and current Edge; otherwise install the Evergreen Runtime)
- No administrator rights required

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

## First run

On the first launch a one-question dialog asks where the shortcut vault should live. The default is `Documents\Shortcuts`; you can pick any folder. The dialog creates the folder and writes a minimal `library.cfg` next to the executable:

```ini
vault=C:\Users\<you>\Documents\Shortcuts|2
display=fullscreen
language=auto
hotkey=0
```

Drop `.lnk` / `.url` files into the vault (subfolders become UI folders), or use the toolbar and the Explorer context menu. To also show Start Menu programs or another folder, add the opt-in lines from [library.cfg.example](library.cfg.example).

`library.cfg` is portable: keep it next to the exe and the whole installation can move.

## Configuration

Each line is `key=value`. Scan roots use `path|maxDepth`.

| Key | Meaning |
|---|---|
| `vault=<path>\|2` | Shortcut vault. Subfolders become folders. Drag-to-folder moves real files. |
| `programs=<start menu>\|6` | Optional. Start-menu shortcuts; installers, uninstallers, help and update entries are filtered out. |
| `root=<dir>\|N` | Optional. Generic scan root; every matching file becomes an entry. |
| `file=<path>` | Add a single file explicitly. |
| `hidden=<path>` | Library-only hide list. Never touches the file. |
| `display=fullscreen\|window` | Startup display mode. |
| `language=auto\|zh\|en` | UI language. `auto` follows the Windows UI language. |
| `hotkey=<word>` | Shortcut hotkey word (low byte VK, high byte modifiers: 1 Shift, 2 Ctrl, 4 Alt). |

Environment variables are **not** expanded; write absolute paths.

## Language

The UI follows the Windows UI language at startup: Chinese Windows gets Chinese, everything else gets English. Override it in `library.cfg` and restart:

```ini
language=auto   # auto | zh | en
```

For a one-off run, `AppLibrary.exe --lang en` (or `--lang zh`) forces the language without changing the config. The first-run dialog uses the same detection, so an English Windows sees an English setup dialog.

## Command line

```bat
AppLibrary.exe --scan                  :: scan only, writes scan_dump.txt
AppLibrary.exe --test                  :: run in a 1200x760 test window
AppLibrary.exe --icon "<shortcut>" out.png
AppLibrary.exe --add "<path>"          :: add a file/folder to the vault
AppLibrary.exe --lang en               :: force English for this run (en | zh)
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
AppLibrary.cs        host: scanning, icons, WebView2, hotkeys, windowing
web/                 UI (index.html, app.js, style.css, vendored libs)
web/libs/            anime.js 5.0.1, Motion (MIT)
web/assets/icons/    Ionicons (MIT) and Material Symbols (Apache-2.0)
tools/fetch-vendor.ps1
build.bat
fetch-vendor.bat
app.ico, app.manifest
```

`web/backdrop.jpg` is a snapshot of your desktop taken at launch. It is gitignored and never leaves the machine.

## Known limitations

- The startup hotkey is a shortcut hotkey owned by Explorer, not a resident global hook. It depends on the desktop `.lnk` existing; the app recreates it if missing.
- A plain web shortcut has no local target, so "reveal" selects the `.url` file.
- Window mode is fixed at 1280×800.
- Standard shell icons only; the only high-res special case is Steam cover art.
- First icon extraction on a large library takes a few seconds; launch waits for icons and shows the logo meanwhile.

## License

MIT — see [LICENSE](LICENSE). Third-party components and their licenses are listed in [THIRD-PARTY.md](THIRD-PARTY.md).
