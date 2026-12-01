# InternetMeter 🌐⚡

> **A high-performance, frosted glass desktop network telemetry widget for Windows 10 & 11.**  
> Engineered with **.NET 8 (WPF)**, hardware-accelerated **Win32 DWM Acrylic**, real-time NDIS throughput sampling, RFC 3550 gaming jitter diagnostics, and per-process traffic attribution.

[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%7C%2011%20(x64)-0078D6?logo=windows&logoColor=white)](https://microsoft.com)
[![Framework](https://img.shields.io/badge/.NET-8.0--windows%20(WPF)-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![Version](https://img.shields.io/badge/Version-2.0.0-10B981?logo=git&logoColor=white)](CHANGELOG.md)
[![Automated Tests](https://img.shields.io/badge/Tests-134%20Passing-10B981?logo=checkmarx&logoColor=white)](Tests/)
[![Developer](https://img.shields.io/badge/Developer-Lex-38BDF8?logo=github&logoColor=white)](https://github.com/iamlexxx)
[![License](https://img.shields.io/badge/License-MIT-38BDF8)](LICENSE)
[![Zero Bloat](https://img.shields.io/badge/Dependencies-Zero%203rd--Party-F59E0B)]()

---

## 📸 Overview & Visual Modes

InternetMeter lives unobtrusively on your desktop as an elegant floating HUD or ultra-compact ribbon, displaying microsecond-accurate physical network throughput, gaming health diagnostics, and per-app bandwidth usage.

```
┌────────────────────────────────────────────────┐
│  ⚡ All Sources    18 ms         📌   [MB/s]   │
├────────────────────────────────────────────────┤
│  ↓ 14.82 MB/s   ╱╲╱╲╱╲_                        │
│  ↑  2.15 MB/s   ~/\~/\~~                       │
├────────────────────────────────────────────────┤
│  42.6 GB / 100.0 GB (42.6%)      18 days left  │
│  [=====================>                     ] │
├────────────────────────────────────────────────┤
│  Session: ↓ 1.42 GB  ↑ 280 MB         ▲ Apps   │
│  ┌──────────────────────────────────────────┐  │
│  │ [Live] Total                   ↗ Report  │  │
│  │  🌐 brave.exe        ↓ 12.40  ↑ 0.12 MB/s│  │
│  │  🎮 steam.exe        ↓  2.10  ↑ 0.05 MB/s│  │
│  │  💬 discord.exe      ↓  0.18  ↑ 0.08 MB/s│  │
│  │  🎧 spotify.exe      ↓  0.14  ↑ 0.01 MB/s│  │
│  └──────────────────────────────────────────┘  │
└────────────────────────────────────────────────┘
```

---

## ✨ Flagship Capabilities

### 1. 🎮 Gaming & VoIP Network Health Monitor
Transforms the classic ping indicator into a live competitive gaming diagnostic suite:
- **RFC 3550 Interarrival Jitter Smoothing**: Calculates packet delay variance in real-time:
  $$J_i = J_{i-1} + \frac{|D(i-1, i)| - J_{i-1}}{16}$$
- **Rolling Packet Loss Tracker**: 20-sample sliding window calculating drop percentages ($0.0\%$ to $100\%$).
- **Bufferbloat Early Warning Engine**: Detects queue saturation under heavy traffic loads ($\ge 2.5\text{ MB/s}$), badging ping spikes directly on the HUD (`⚠ Bufferbloat`).
- **Composite Quality Grading**: Automatic benchmark grades (**A+ Esports Ready**, **A**, **B**, **C**, **D**, **F**).
- **Interactive Flyout Card**: Single-click on the ping badge reveals a frosted glass telemetry diagnostic flyout.

### 2. 📊 Monthly Data Cap & Hotspot Quota Alerts
Ideal for metered broadband, cellular 4G/5G hotspots, and remote work tethering:
- **Leap-Safe Billing Cycles**: Automatically calculates cycle boundaries handling months with 28, 29, 30, or 31 days and leap years.
- **HUD Glass Progress Gauge**: Frosted progress bar with dynamic threshold coloring (Emerald `#10B981` $\to$ Amber `#F59E0B` $\to$ Crimson `#EF4444`).
- **Tiered Action Center Toast Notifications**: Dispatches native Windows balloon notifications at Warning ($80\%$), Critical ($95\%$), and Exceeded ($100\%$) consumption thresholds with single-fire deduplication.
- **Dedicated Configuration Modal**: Quick presets (`25 GB` to `2 TB`), reset day slider ($1 - 31$), and live cycle date calculation preview.

### 3. 📈 Rolling 60-Minute Detailed Bandwidth Analytics Window
Dedicated high-resolution vector visualization window (`Ctrl+Shift+A`):
- **Continuous Ring Buffer**: Up to 3,600 samples recorded at 1Hz ($< 1.5\text{ MB}$ memory footprint).
- **Multi-Resolution Timeframes**: Switch smoothly between `15 Minutes`, `30 Minutes`, and `60 Minutes`.
- **Interactive Crosshair Scrubber**: Hover over the graph to inspect exact throughput, timestamps, and the top transmitting application active at that precise second.
- **Hero Metrics**: Peak download throughput, peak upload throughput, total moved volume, and average rates.
- **Instant CSV Export**: One-click RFC 4180 CSV export dumped directly to Downloads folder.

### 4. 🔍 Process Network Inspector & Historical Journal
- **Kernel ETW Per-App Tracking**: Uses native Win32 ETW (`Microsoft-Windows-Kernel-Network` when running as Administrator) to accurately measure per-process TCP/UDP send & receive bytes without third-party drivers, with automatic standard-user fallback. Expanding the **Apps** / Process Inspector drawer (`▾ Apps` or `Ctrl+Shift+P`) without admin privileges prompts to relaunch as Administrator for accurate ETW tracking.
- **Top Transmitting Applications**: Real-time per-process socket attribution showing the top 4 applications with native process executable icons.
- **Live vs Cumulative Toggles**: Toggle between instantaneous throughput and cumulative session transfer (`MB`/`GB`).
- **Traffic Usage Report Window (`Ctrl+Shift+R`)**: Live-updating (`1s` refresh) searchable journal across **`Current Session`**, **`Today (24h)`**, and **`This Month`**, featuring a **Per-App Uptime** column (live OS `Process.StartTime` in Current Session, `—` when closed, persisted daily active duration in historical views), **sortable columns** (`Application`, `Uptime`, `Download`, `Upload`, `Total`, `Share`), double-click to locate the executable in Explorer, and CSV export (`Uptime_Seconds,Formatted_Uptime`).

### 5. 🎨 Designer Themes & UI Scaling
- **Five Curated Palettes**:
  - **Emerald & Sky (Default)**: `#10B981` download $\downarrow$ with `#38BDF8` upload $\uparrow$ on deep `#0D0F18` OLED slate.
  - **Cyberpunk Neon**: Electric `#F43F5E` (Hot Magenta $\downarrow$) and `#06B6D4` (Cyan $\uparrow$).
  - **Monochrome Stealth**: Crisp `#F8FAFC` typography with muted `#64748B` slate accents.
  - **Solar Amber**: Warm `#F59E0B` (Amber $\downarrow$) and `#EAB308` (Gold $\uparrow$) blue-light reduction setup.
  - **Light (Daylight)**: Clean `#F8FAFC` daylight surface with `#059669` download $\downarrow$, `#0284C7` upload $\uparrow$, and high-contrast `#0F172A` slate typography across all HUD panels, menus, and modal windows.
- **Proportional UI Scaling**: Scales proportionally across high-DPI displays (`242.0 px` base HUD width):
  - `85% (Compact)` ($205.7\text{ px}$ width)
  - `100% (Standard)` ($242.0\text{ px}$ width)
  - `125% (Large)` ($302.5\text{ px}$ width)
  - `150% (Extra Large)` ($363.0\text{ px}$ width)

### 6. 👻 Ghost Mode & Screen Edge Snapping
- **Click-Through Ghost Mode (`Ctrl+Shift+G`)**: Passes mouse clicks cleanly through to underlying full-screen games, IDEs, and browsers.
- **Screen Edge Magnetic Snapping**: Snaps to monitor edges and sits cleanly above the Windows Taskbar within working area boundaries.
- **Compact Micro Ribbon Mode (`Ctrl+Shift+D`)**: Collapses down to an ultra-thin 20px horizontal status pill.

---

## ⌨️ Global Keyboard Shortcuts

| Shortcut | Action | Description |
|---|---|---|
| <kbd>Ctrl</kbd> + <kbd>Shift</kbd> + <kbd>D</kbd> | **Toggle Compact Ribbon** | Switch between Full HUD and 20px Micro Ribbon |
| <kbd>Ctrl</kbd> + <kbd>Shift</kbd> + <kbd>G</kbd> | **Toggle Ghost Mode** | Enable/disable click-through transparency |
| <kbd>Ctrl</kbd> + <kbd>Shift</kbd> + <kbd>P</kbd> | **Toggle Process Inspector** | Expand/collapse the top applications panel |
| <kbd>Ctrl</kbd> + <kbd>Shift</kbd> + <kbd>R</kbd> | **Traffic Usage Report** | Summon the historical traffic journal window |
| <kbd>Ctrl</kbd> + <kbd>Shift</kbd> + <kbd>A</kbd> | **Bandwidth Analytics** | Open the 60-minute rolling vector graph window |

---

## 🛠️ Architecture & Tech Stack

```mermaid
flowchart TD
    subgraph UI ["Presentation Layer (WPF / Win32)"]
        MW["MainWindow.xaml (Compact HUD, Micro Ribbon & Tray Menu)"]
        URW["UsageReportWindow.xaml (Session & Historical Journal)"]
        BAW["BandwidthAnalyticsWindow.xaml (Vector Graph)"]
        DCW["DataCapConfigWindow.xaml (Quota Dialog)"]
        ABW["AboutWindow.xaml & AboutDetailsWindow.xaml (App Info & Specs)"]
        APW["AdminPromptWindow.xaml (Elevation Prompt)"]
    end

    subgraph VM ["ViewModel Layer (MVVM)"]
        MVM["MainViewModel"]
        BAVM["BandwidthAnalyticsViewModel"]
        DCVM["DataCapConfigViewModel"]
    end

    subgraph Services ["Core Telemetry & Service Layer"]
        NS["NetworkService (NDIS Traffic Sampling)"]
        ENM["EtwNetworkMonitorService (Kernel TCP/UDP ETW)"]
        PNS["ProcessNetworkService (ETW + Process/Socket Attribution)"]
        TJS["TrafficJournalService (Session & JSON History Persistence)"]
        PS["PingService (ICMP & RFC 3550 Jitter Engine)"]
        RHS["RollingHistoryService (3,600s Ring Buffer)"]
        DCS["DataCapService (Leap-Safe Quota & Alerts)"]
        ASS["AutoStartService (Win32 Registry HKCU)"]
        STS["SettingsService (%APPDATA% JSON Store)"]
    end

    UI --> VM
    UI --> TJS
    VM --> Services
    PNS --> ENM
```

- **Runtime**: [.NET 8.0-windows](https://dotnet.microsoft.com/download/dotnet/8.0)
- **Framework**: Windows Presentation Foundation (WPF) with Win32 DWM interop
- **Testing**: xUnit with 134 automated tests in [`Tests/`](Tests/)
- **Zero Third-Party NuGets**: Clean, self-contained architecture with minimal memory footprint ($< 25\text{ MB}$ resting RAM).

---

## 🚀 Building & Running

### Prerequisites
- Windows 10 (Build 19041+) or Windows 11
- [.NET 8.0 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

### Clone & Build
```powershell
# Clone the repository
git clone https://github.com/iamlexxx/InternetMeter.git
cd InternetMeter

# Restore dependencies & compile
dotnet build -c Release

# Run automated tests
dotnet test Tests/InternetMeter.Tests.csproj

# Publish release executable (recommended helper closes any running publish\InternetMeter.exe first)
.\build.bat

# Or publish directly via dotnet CLI
dotnet publish InternetMeter.csproj -c Release -r win-x64 --self-contained false -o publish
```

The compiled binary will be placed at `publish/InternetMeter.exe`.

---

## 📁 Configuration & Data Storage

All user configurations and persistent historical traffic logs are stored in:
```
%APPDATA%\InternetMeter\
├── settings.json         # User preferences, themes, scale, data cap, hotkeys
└── usage_history.json    # Daily aggregated traffic journal by process
```

---

## 👤 Author & Developer

- **Lead Developer**: **Lex**
- **GitHub**: [@iamlexxx](https://github.com/iamlexxx)
- **Official Repository**: [https://github.com/iamlexxx/InternetMeter](https://github.com/iamlexxx/InternetMeter)

---

## 📄 License

This project is licensed under the [MIT License](LICENSE).

