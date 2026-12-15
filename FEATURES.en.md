# AppLibrary — Features & Design Summary

> Concise English summary. The detailed Chinese design log and changelog are in [FEATURES.md](FEATURES.md).
>
> Last updated: 2026-12-15

## 1. What it is

A Windows full-screen Launchpad: a small C# WinForms host handles scanning, icon extraction, WebView2 hosting, global hotkeys, tray and window management; the UI is local HTML/CSS/JS in `web/`, loaded over `file://`. All app entries come from a real shortcut folder (the vault), so the desktop can stay empty.

## 2. Storage model & portability

- **Config:** `%APPDATA%\AppLibrary\library.cfg` by default. Portable mode if `library.cfg` or `portable.txt` sits next to the exe, or when started with `--portable`.
- **Local data:** `%LOCALAPPDATA%\AppLibrary\` (cache, layout, logs, optional backdrop). Override with `--data-dir=<path>` or `APPLIBRARY_DATA_DIR`. In portable mode these live beside the exe.
- Saves are atomic (temp file + replace). Failures are logged to `app.log` and shown in the UI instead of being swallowed.
- The vault default is `Documents\Shortcuts`; folders are real subdirectories. Start Menu, Desktop and extra scan roots are opt-in.

## 3. Vault, folders, drag & drop

- Phone-style folders; dropping a tile on the folder center moves the file (external entries are copied/created as shortcuts; originals are untouched).
- Drag-to-reorder works for loose tiles and folders together, and inside folders; order is saved to `layout.txt`.
- Drag out of a folder onto the breadcrumb or top "Move out" zone.
- **External drag & drop:** OLE `IDropTarget` registered on the form and WebView2 child HWNDs (`CF_HDROP`); files/folders dropped anywhere import into the vault root, or into the folder tile under the pointer. Non-shortcut files/folders get a shortcut in the vault; duplicates are skipped. An overlay explains the target while dragging.
- Undo stack in the host: move, group, rename, auto-group, hide and import produce a toast with Undo.

## 4. Search & aliases

- Matches names, paths, custom aliases, fuzzy subsequences, and Chinese pinyin initials/phrases (e.g. `wx` → 微信, `vsc` → Visual Studio Code).
- Per-entry aliases (`alias=path|text`, right-click → Set alias) are shown under the tile and cached in cache v6.

## 5. Auto-group suggestions

- Keyword rules for Games, Design & Photo, Network, Development, AI Tools, Media, Office & Study, System; folder names and rule copy are localized in English.
- Discoverable: proactive prompt when grouping is possible, toolbar badge, review dialog with per-group checkboxes, and Undo after applying.
- Only moves shortcuts at the vault root; already grouped items are not touched.

## 6. Settings

Display mode, UI language (auto/zh/en with reload), global hotkey recording, autostart, keep in tray, backdrop opt-in, Explorer context-menu toggle, change vault location (optionally moving files), scan-root management (add/remove/enable/disable; vault cannot be disabled/removed), open vault folder, open logs folder, hidden-item restore page, quick tour, restart, version display.

## 7. Global hotkey, tray, autostart

- App-owned `RegisterHotKey` (requires Ctrl/Alt/Shift + key) with conflict detection and previous-setting rollback; stored as `hotkey=<word>`.
- Tray icon via `NotifyIcon`; closing hides to tray when tray/autostart is enabled; tray menu has Open/Settings/Exit.
- `--tray` starts hidden in the tray. Autostart uses HKCU Run `"AppLibrary.exe" --tray` (no admin).
- Single instance via named mutex; a second launch signals the running instance to show.

## 8. Onboarding

- First-run wizard: language, vault path, optional Start Menu/Desktop scanning, desktop shortcut, Explorer menu, autostart + optional hotkey recording, backdrop consent (unchecked by default), privacy note.
- Empty state: Import from Start Menu / Add files / Open vault folder; empty folder offers Back and drag hints.
- 4-step spotlight tour (search, categories, toolbar, drag & drop), reopenable via toolbar `?` or Settings → Quick tour; `localStorage` tracks "seen" but `?` always forces it.
- Drag hints and external-drop overlay explain folder center vs edges vs top move-out.

## 9. Desktop backdrop & privacy

- `backdrop=solid` (default) or `desktop` (opt-in). Snapshot is captured only when opted in, stored locally as `backdrop.jpg` in the local data dir, never uploaded, never written under `web/`, and deleted immediately when switched off.

## 10. Logs & diagnostics

Central logs folder (`logs/app.log`, `scan.log`, `add.log`, `scan_dump.txt`), surfaced errors for scan/import/config/hotkey/Explorer/tray failures, and Settings → Open logs folder.

## 11. Internationalization

Chinese source strings; `web/i18n.js` provides the English UI map (`tr/trf/translateStatic`), host uses `L.T(zh, en)`. Language follows Windows and can be overridden in Settings or `language=`; `--lang en|zh` forces a single run.

## 12. Explorer integration

HKCU context menu entries on `*` and `Directory` (`AppLibraryAdd`) labeled "Create shortcut in AppLibrary" / "在应用库中创建快捷方式"; equivalent CLI `--add`. Toggleable in Settings and wizard.

## 13. Build & release

- `build.bat` compiles `AppLibrary.cs` with .NET Framework `csc.exe` (x64, C# 5); `fetch-vendor.bat` downloads WebView2 SDK 1.0.2210.55 into gitignored `vendor/`.
- `VERSION` drives the version shown in Settings.
- `package.bat` + `tools/package.ps1` produce `dist/AppLibrary-v<version>-win-x64.zip` (exe, WebView2 DLLs, `web/`, docs, licenses; user/runtime files excluded).
- `.github/workflows/release.yml` validates tag vs `VERSION`, builds and packages on `windows-latest`, uploads the zip artifact, and publishes a GitHub Release on `v*` tags.

## 14. Known limitations

Global hotkey must not conflict and needs the app running in the tray; window mode fixed at 1280×800; plain `.url` shortcuts have no local target to reveal; icons beyond shell/Steam are extracted at first scan (cached afterwards).
