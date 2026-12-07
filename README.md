<div align="center">

# WinSpotlight

**A fast, lightweight, macOS Spotlight-style desktop launcher for Windows built with C# (.NET 8.0) and WPF.**

[![.NET 8.0](https://img.shields.io/badge/.NET-8.0-512BD4?style=flat-square&logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![WPF](https://img.shields.io/badge/UI-WPF%20(Windows)-0078D4?style=flat-square&logo=windows&logoColor=white)](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/)
[![License: MIT](https://img.shields.io/badge/License-MIT-22C55E?style=flat-square)](./LICENSE)
[![Built with Antigravity](https://img.shields.io/badge/Built%20with-Antigravity-6366F1?style=flat-square)](https://antigravity.google/)

<br />

![WinSpotlight Preview](./assets/preview.png)

</div>

---

## Overview

**WinSpotlight** brings the speed, minimalism, and keyboard-first workflow of macOS Spotlight to Windows — without Electron bloat or heavy background processes. It runs quietly in the Windows System Tray, opens centered in the upper third of your screen in under 50ms via **`Alt + Space`**, and gives you instant access to installed apps, local files, live math & unit conversions, web searches, and system commands.

> **Note:** This project was **Built with Antigravity**.

---

## Features

- **Instant Global Hotkey & System Tray Lifecycle**
  - Registers global **`Alt + Space`** via Win32 `RegisterHotKey` (and cleanly unregisters on exit).
  - Lives silently in the Windows System Tray (`NotifyIcon`) with a dark-styled context menu (**Open Spotlight**, **Re-index Apps**, **Exit**) and single-instance protection.
  - Opens focused and ready to type in under 50ms; dismisses instantly on **`Esc`** or window focus loss (`Deactivated`).

- **App Launcher, Native Icons & Fuzzy Ranking**
  - Indexes applications from Common/User Start Menu folders and Desktop shortcuts (`.lnk`, `.exe`) via native COM `IShellLinkW`.
  - Extracts crisp, high-resolution native Windows icons via `IShellItemImageFactory` (with `SHGetFileInfo` fallback) and caches frozen `BitmapSource` instances in memory.
  - Ranks results using a fast subsequence fuzzy matcher (exact, prefix, word-boundary, acronym, and CamelCase aware) combined with launch frequency persisted locally in `%LocalAppData%\WinSpotlight\usage.json`.

- **Instant Calculator & Unit Converter**
  - Evaluates live mathematical expressions as you type using a built-in recursive-descent parser:
    - Arithmetic & grouping: `(1450 * 0.18) + 250`, `2^10`, `10 % 3`
    - Functions & constants: `sqrt(144)`, `sin(pi/2)`, `log(1000)`, `abs(-42)`, `pow(2, 8)`
    - Percentages: `25% of 400`, `200 + 15%`, `200 - 15%`
  - Converts common units on the fly:
    - Length (`15 km to mile`, `100 cm to inch`), Temperature (`72 f to c`, `100 c to f`), Mass (`5 kg to lbs`), Data (`1024 mb to gb`), Volume, Speed, Time, and Area.
  - Surfaces the live result as the top item; press **`Enter`** to copy the result straight to your clipboard.

- **Fast File & Folder Search**
  - Asynchronously indexes `Desktop`, `Documents`, and `Downloads` in the background (ignoring heavy build/VCS folders such as `.git`, `node_modules`, `bin`, and `obj`).
  - Keeps the index live in real time using `FileSystemWatcher`.
  - Press **`Enter`** to open with the default app, or **`Ctrl + Enter`** to reveal and highlight the file in Windows File Explorer (`explorer.exe /select`).

- **Quick Web Search & System Commands**
  - Jump directly into Google (`g <query>`), YouTube (`yt <query>`), or GitHub (`gh <query>`), with an automatic **"Search Google for '\<query\>'"** fallback whenever no local items match.
  - Execute built-in power and maintenance actions with `/` slash commands (`/lock`, `/sleep`, `/restart`, `/shutdown`, `/trash`).

- **Dark Glassmorphic UI**
  - Borderless floating dark card (`#1E1E22` with subtle opacity, `1px` `#33333A` border, `14px` corner radius, and soft drop shadow).
  - Compact single search bar that dynamically expands downward only when results are present (up to 8 visible items) with color-coded category badges (`App`, `Calculator`, `File`, `Command`, `Web`) and contextual keyboard hints.

---

## Keyboard Shortcuts

| Shortcut | Action |
| :--- | :--- |
| **`Alt + Space`** | Toggle WinSpotlight from anywhere in Windows |
| **`↑`** / **`↓`** | Navigate up and down through search results |
| **`Enter`** | Launch app, open file, copy calculator result, run command, or open web search |
| **`Ctrl + Enter`** | Reveal selected file or application in Windows File Explorer |
| **`Esc`** | Immediately hide WinSpotlight |

### Quick Prefixes & System Commands

| Input | Description | Category |
| :--- | :--- | :--- |
| `g <query>` | Search Google in your default browser | `Web` |
| `yt <query>` | Search YouTube in your default browser | `Web` |
| `gh <query>` | Search GitHub repositories and code | `Web` |
| `/lock` | Lock the Windows workstation | `Command` |
| `/sleep` | Put the PC into low-power sleep mode | `Command` |
| `/restart` | Restart Windows immediately | `Command` |
| `/shutdown` | Shut down Windows immediately | `Command` |
| `/trash` | Empty the Windows Recycle Bin | `Command` |

---

## Tech Stack & Architecture

- **Runtime & UI:** C#, .NET 8.0 (`net8.0-windows`), WPF, `System.Windows.Forms.NotifyIcon`
- **Dependencies:** **Zero third-party NuGet packages** — pure .NET BCL + native Win32/COM interop for minimal memory footprint and fast cold startup.
- **Pattern:** Clean MVVM architecture separating Views, ViewModels, Models, Services, and Helpers.
- **Native Windows APIs:**
  - `user32.dll` (`RegisterHotKey`, `UnregisterHotKey`, `SetForegroundWindow`, `LockWorkStation`)
  - `shell32.dll` (`IShellItemImageFactory`, `SHGetFileInfo`, `SHGetKnownFolderPath`, `SHEmptyRecycleBinW`)
  - `powrprof.dll` (`SetSuspendState`)
  - COM `IShellLinkW` / `IPersistFile` for zero-dependency `.lnk` shortcut resolution

### Project Structure

```text
WinSpotlight/
├── assets/
│   ├── app.ico                          # Multi-resolution app & system tray icon
│   └── preview.png                      # README UI preview screenshot
├── src/
│   └── WinSpotlight/
│       ├── Helpers/
│       │   ├── Converters.cs            # WPF value converters (visibility & badge brushes)
│       │   ├── FuzzyMatcher.cs          # Subsequence & word-boundary fuzzy scorer
│       │   ├── NativeMethods.cs         # Win32 & Shell P/Invoke declarations
│       │   ├── ObservableObject.cs      # Lightweight INotifyPropertyChanged base
│       │   ├── RelayCommand.cs          # Lightweight ICommand implementation
│       │   └── ShellLinkResolver.cs     # Native COM IShellLinkW shortcut resolver
│       ├── Models/
│       │   ├── IndexedApp.cs
│       │   ├── IndexedFile.cs
│       │   ├── ResultCategory.cs
│       │   ├── SearchResultItem.cs
│       │   ├── SystemCommandDefinition.cs
│       │   └── UsageEntry.cs
│       ├── Resources/
│       │   └── Styles.xaml              # Dark glassmorphic styles & slim scrollbar
│       ├── Services/
│       │   ├── AppIndexerService.cs     # Start Menu & Desktop app indexer
│       │   ├── CalculatorService.cs     # Recursive-descent math & unit converter
│       │   ├── FileIndexerService.cs    # Async file indexer + FileSystemWatcher
│       │   ├── GlobalHotkeyService.cs   # Win32 Alt+Space global hotkey hook
│       │   ├── IconExtractorService.cs  # High-res shell icon extractor + cache
│       │   ├── SearchOrchestratorService.cs
│       │   ├── SystemCommandService.cs  # /lock, /sleep, /restart, /shutdown, /trash
│       │   ├── TrayIconService.cs       # System tray NotifyIcon & dark menu
│       │   ├── UsageTrackerService.cs   # Local JSON frequency persistence
│       │   └── WebSearchService.cs      # g/yt/gh prefixes & Google fallback
│       ├── ViewModels/
│       │   └── MainViewModel.cs         # Search state, selection, async icon hydration
│       ├── Views/
│       │   ├── MainWindow.xaml          # Borderless glassmorphic spotlight card
│       │   └── MainWindow.xaml.cs       # Positioning, focus lifecycle & keyboard nav
│       ├── App.xaml
│       ├── App.xaml.cs                  # Single-instance mutex, DI & lifecycle cleanup
│       └── WinSpotlight.csproj
├── .gitignore
├── LICENSE
├── README.md
└── WinSpotlight.sln
```

---

## Getting Started

### Prerequisites

- **Windows 10** (1903+) or **Windows 11**
- **[.NET 8.0 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)** (or newer, with .NET Desktop Runtime)

### Build & Run

```powershell
# 1. Clone the repository
git clone https://github.com/<your-username>/WinSpotlight.git
cd WinSpotlight

# 2. Build the solution
dotnet build

# 3. Run WinSpotlight
dotnet run --project src/WinSpotlight
```

WinSpotlight starts quietly in your **System Tray** — press **`Alt + Space`** at any time to summon the search bar.

### Publish a Release Build

```powershell
dotnet publish src/WinSpotlight/WinSpotlight.csproj -c Release -r win-x64 --self-contained false
```

---

## License

This project is licensed under the [MIT License](./LICENSE).

---

<div align="center">
  <sub>Built with <strong>Antigravity</strong></sub>
</div>
