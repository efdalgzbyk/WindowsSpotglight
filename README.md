<div align="center">

# WinSpotlight

**A fast, lightweight, customizable macOS Spotlight-style desktop launcher for Windows built with C# (.NET 8.0) and WPF.**

[![Version](https://img.shields.io/badge/Version-3.1.0-6366F1?style=flat-square)](./src/WinSpotlight/WinSpotlight.csproj)
[![Website](https://img.shields.io/badge/Website-Theme%20Studio-EC4899?style=flat-square)](https://efdalgzbyk.github.io/WindowsSpotglight/#theme-studio)
[![.NET 8.0](https://img.shields.io/badge/.NET-8.0-512BD4?style=flat-square&logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![WPF](https://img.shields.io/badge/UI-WPF%20(Windows)-0078D4?style=flat-square&logo=windows&logoColor=white)](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/)
[![Zero Dependencies](https://img.shields.io/badge/Dependencies-Zero%203rd--Party-10B981?style=flat-square)](#tech-stack--architecture)
[![License: MIT](https://img.shields.io/badge/License-MIT-22C55E?style=flat-square)](./LICENSE)
[![Built with Antigravity](https://img.shields.io/badge/Built%20with-Antigravity-6366F1?style=flat-square)](https://antigravity.google/)

<br />

![WinSpotlight v2 Preview](./assets/preview.png)

</div>

---

## Overview

**WinSpotlight** brings the speed, minimalism, and keyboard-first workflow of macOS Spotlight and Raycast to Windows — with **zero third-party NuGet dependencies** and strict RAM guardrails. It sits quietly in the Windows System Tray, opens centered on your active monitor in under 50ms via **`Alt + Space`** (customizable), and lets you launch desktop & Microsoft Store apps, switch open windows, search local files, calculate math/units/live currency, recall clipboard history, run quick terminal commands, and customize the search bar shape to match your taste.

> **Note:** This project was **Built with Antigravity**.

---

## Features (v3.1)

### What's New in v3.1
- **Automatic Windows Startup:** Automatically registers WinSpotlight to start silently in the System Tray on Windows sign-in (`HKCU\...\Run` with Startup-folder fallback and path reconciliation), toggleable anytime from the tray menu or Settings.
- **Adaptive Theme Sizing & Zero Clipping:** Dynamically sizes to every `.wstheme` width (Unified & Detached layouts) and active monitor work area with DPI-accurate positioning and Acrylic clip updates.
- **Quick Look Split-View Preview (`Tab`):** Press `Tab` on any result to preview scaled images, text/code snippets, folder contents, clipboard entries, bookmark URLs, and file metadata in a matching right-hand panel.
- **Structured File Filters & Content Search:** Supports `ext:pdf`, `ext:jpg,png`, `folder:downloads`, `type:folder`, and async `content:<text>` full-text search.
- **Pinned Quick Access (`Ctrl + P`) & Empty-Bar Suggestions:** Pin favorite apps, files, bookmarks, or commands and access pinned/top-used items immediately when opening the empty bar.
- **Browser Bookmarks (`bm` & Global) & Direct Chrome Search (`chrome` / `c`):** Auto-indexes Chromium bookmarks (Chrome, Edge, Brave, Vivaldi, Opera) and adds direct Google Chrome search (`chrome <query>`, `c <query>`, plus an always-available bottom Chrome search option).

### Performance, RAM Optimization & Clean Uninstall (v3.0)
- **64-Bit `CharMask` Pre-Filter & Top-K Search:** Rejects 95%+ of non-matching entries across 25,000 indexed files in a single bitwise CPU instruction with zero LINQ sorting and lazy highlight-index calculation (only for the final visible items).
- **Idle RAM Trimming (`MemoryOptimizerService`):** Automatically compacts managed memory, prunes stale LRU icons, and trims the Windows process working set (`SetProcessWorkingSetSizeEx`) 4 seconds after the launcher or Settings window closes.
- **Zero-Residue One-Click Uninstaller:** Accessible from **Windows Settings → Apps → Installed Apps → WinSpotlight → Uninstall**, inside **Settings → General → Uninstall**, or via **`/uninstall`**. Cleanly removes Startup entries, `winspotlight://` & `.wstheme` associations, shortcuts, optional `%LocalAppData%\WinSpotlight` data, and self-deletes `WinSpotlight.exe` on exit (plus standalone fallback [scripts/uninstall-winspotlight.ps1](./scripts/uninstall-winspotlight.ps1)).

### Core Launcher & System Integration
- **Global Hotkey & System Tray Lifecycle:** Configurable global hotkey (default `Alt + Space`) via Win32 `RegisterHotKey`, dark-styled `NotifyIcon` tray menu (*Open Spotlight*, *Settings & Appearance*, *Re-index Apps*, *Exit*), and single-instance mutex protection.
- **Active Monitor Positioning:** Automatically opens centered in the upper third of whichever monitor currently holds your mouse cursor, with mixed-DPI awareness (`GetDpiForMonitor`).
- **Desktop + Microsoft Store (UWP) App Launcher:** Indexes Start Menu and Desktop `.lnk`/`.exe` shortcuts via native COM `IShellLinkW`, plus **Microsoft Store / UWP apps** via `shell:AppsFolder`.
- **Fuzzy Search with Match Highlighting & Frequency Ranking:** Scores Exact > Prefix > Substring > Acronym (`vsc` → **V**isual **S**tudio **C**ode) > Subsequence, highlights matched letters in your accent color, and learns from your launch frequency (`%LocalAppData%\WinSpotlight\usage.json`).
- **RAM-Bounded High-Res Native Icons:** Extracts 48×48 frozen `BitmapSource` icons via `IShellItemImageFactory` into an LRU memory cache capped at 250 entries (~2.3 MB max).

### Productivity Power Tools
- **Instant Calculator, Unit Converter & Live Currency Converter:**
  - Math: `(1450 * 0.18) + 250`, `sqrt(144)`, `25% of 400`, `200 + 15%`, `2^10`, trig/log functions.
  - Units: `15 km to mile`, `100 cm to inch`, `72 f to c`, `1024 mb to gb`, mass, volume, speed, time, area.
  - Live Currency: `100 usd to try`, `50 eur in usd`, `$100 to tl`, `€200 to gbp` — cached locally for 6 hours (`rates.json`) with offline fallback rates.
- **Fast File & Folder Search:** Asynchronously indexes `Desktop`, `Documents`, `Downloads`, plus any custom folders added in Settings, kept live via `FileSystemWatcher`.
- **Clipboard History (`/clip`):** Zero-polling Win32 `AddClipboardFormatListener` capturing up to 50 text items (4 KB cap each) searchable via `/clip <filter>` and clearable via `/clip clear`.
- **Open Window Switcher (`w ` & Global Search):** On-demand Win32 `EnumWindows` + DWM cloaked-frame filtering to jump directly to any open or minimized window.
- **Quick Terminal Runner (`>`):** Type `> ipconfig` or `> ping google.com` to run commands in Windows Terminal (`wt.exe`) or PowerShell (`Ctrl + Shift + Enter` for Administrator).
- **Double-Enter Safety Confirmation:** Destructive system commands (`/restart`, `/shutdown`, `/trash`) arm on the first `Enter` and execute only on a second `Enter` confirmation.
- **Customizable Web Search Shortcuts:** Built-in `g`, `yt`, `gh`, `wiki`, `tr` prefixes plus user-defined shortcuts and automatic Google fallback when no local matches exist.

### Design Engine & `.wstheme` Personalization Studio (`/settings` or `Ctrl + ,`)
- **Declarative `.wstheme` v1 Design Engine:** 100% pure-visual JSON themes shared 1:1 with the **[Web Theme Studio](https://efdalgzbyk.github.io/WindowsSpotglight/#studio)**.
- **9 Built-in Showcase Themes:** *macOS Midnight Glass*, *Arc Detached Floating*, *Cyberpunk Neon Rim*, *Terminal Mono Pill*, *Frosted Paper Light*, *Nord Sharp Minimal*, plus 3 image-backed themes — **Tokyo Rain (Anime)**, **Midnight JDM (Cars)**, and **Obsidian Rift (Gaming)**.
- **Custom Background Images (Anime, Cars, Gaming, Local Photos & HTTPS URLs):** Supports adjustable blur, opacity, and dark readability scrims with strict RAM protection (`DecodePixelWidth = 900`, ~1.5 MB per active backdrop).
- **1-Click Web Install & Drag-and-Drop:** Registers `winspotlight://theme?data=<base64url>` and `.wstheme` file associations (no Admin required) with Named Pipe IPC forwarding into the running tray instance.
- **Full Visual Control:** Unified vs. Detached floating layouts, gradient backgrounds & neon gradient borders, colored glow shadows, 5 fonts, 6 search icons, 4 selection styles (`leftBar`, `filledPill`, `glowOutline`, `minimal`), 4 badge styles (`pill`, `outline`, `dot`, `hidden`), and 4 open animations (`slideDown`, `scalePop`, `fade`, `none`).

<div align="center">
  <img src="./assets/preview-jdm.png" alt="WinSpotlight Detached JDM Car Theme" width="760" />
  <br /><br />
  <img src="./assets/settings-preview.png" alt="WinSpotlight v2.1 Theme Gallery" width="760" />
</div>

---

## Keyboard Shortcuts

| Shortcut | Action |
| :--- | :--- |
| **`Alt + Space`** *(configurable)* | Toggle WinSpotlight on the active monitor |
| **`↑`** / **`↓`** | Navigate through search results |
| **`Enter`** | Launch app, open file, focus window, copy calc/clipboard result, or run command |
| **`Tab`** | Toggle the **Quick Look** split-view preview pane |
| **`Ctrl + P`** | Pin or unpin the selected app, file, bookmark, or command to Quick Access |
| **`Ctrl + Enter`** | Reveal selected file or application in Windows File Explorer (`explorer.exe /select`) |
| **`Ctrl + Shift + Enter`** | Run selected desktop app or terminal command as **Administrator** |
| **`Ctrl + C`** | Copy selected item's path, URL, or result directly to the clipboard |
| **`Ctrl + ,`** | Open the **Settings & Personalization** window |
| **`Esc`** | Immediately hide WinSpotlight |

### Prefixes & Built-in Commands

| Input | Description | Category |
| :--- | :--- | :--- |
| `> <command>` | Run shell command in Windows Terminal / PowerShell | `Terminal` |
| `chrome <query>` · `c <query>` | Search Google or open a URL directly in Google Chrome (`chrome.exe`) | `Web` |
| `bm [query]` | List or filter browser bookmarks (Edge, Chrome, Brave, Vivaldi, Opera) | `Bookmark` |
| `ext:pdf` · `folder:downloads` · `content:foo` | Filter files by extension, folder, type (`type:folder`), or text content | `File` |
| `w <query>` | List or filter currently open desktop windows | `Window` |
| `/clip [filter]` | Search saved clipboard history (`/clip clear` to wipe) | `Clipboard` |
| `/settings` | Open Preferences & Search Bar Appearance Studio | `Command` |
| `/lock` · `/sleep` | Lock workstation or put PC to sleep | `Command` |
| `/restart` · `/shutdown` · `/trash` | Restart, shut down, or empty Recycle Bin *(double-Enter confirmed)* | `Command` |
| `/uninstall` | Open clean zero-residue uninstaller dialog | `Command` |
| `g` · `yt` · `gh` · `wiki` · `tr <query>` | Quick web search *(editable in Settings)* | `Web` |

---

## Tech Stack & Architecture

- **Stack:** C#, .NET 8.0 (`net8.0-windows`), WPF, `System.Windows.Forms.NotifyIcon`, zero third-party NuGet packages.
- **Native Win32 / COM APIs:** `RegisterHotKey`, `AddClipboardFormatListener`, `EnumWindows`, `DwmGetWindowAttribute`, `SetWindowCompositionAttribute`, `CreateRoundRectRgn`, `GetDpiForMonitor`, `IShellLinkW`, `IShellItem` (`FOLDERID_AppsFolder`), and `IShellItemImageFactory`.

<div align="center">
  <img src="./assets/architecture.png" alt="WinSpotlight v2.0 Architecture" />
</div>

---

## Getting Started

### Prerequisites

- **Windows 10** (1903+) or **Windows 11**
- **[.NET 8.0 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)** (only needed for building from source or running the portable `.exe`)

### Build & Run from Source

```powershell
git clone https://github.com/<your-username>/WinSpotlight.git
cd WinSpotlight
dotnet build
dotnet run --project src/WinSpotlight
```

### Build Single-File `.exe` Releases

Run the included release script to produce ready-to-run single-file `.exe` binaries in `.\publish\`:

```powershell
# Builds BOTH portable (~0.5 MB) and standalone self-contained (~68 MB) .exe files
.\scripts\build-release.ps1

# Or build only one mode:
.\scripts\build-release.ps1 -Mode Portable
.\scripts\build-release.ps1 -Mode Standalone
```

---

## License

This project is licensed under the [MIT License](./LICENSE).

---

<div align="center">
  <sub>Built with <strong>Antigravity</strong></sub>
</div>
