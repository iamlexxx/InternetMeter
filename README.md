<p align="center">
  <img src="assets/readme-banner.jpg" alt="InternetMeter Hero Banner showcasing Floating HUD and Notch Mode" width="100%" />
</p>

# InternetMeter

> **A lightweight floating desktop network telemetry, analytics, and gaming diagnostic HUD for Windows 10 & 11.**  
> Engineered with **.NET 8 (WPF)**, native **Win32 ETW / NDIS** telemetry, RFC 3550 gaming jitter diagnostics, and per-process traffic attribution.

[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%7C%2011%20(x64)-0078D6?logo=windows&logoColor=white)](https://microsoft.com)
[![Framework](https://img.shields.io/badge/.NET-8.0--windows%20(WPF)-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![Version](https://img.shields.io/badge/Version-3.0.1-10B981?logo=git&logoColor=white)](CHANGELOG.md)
[![Zero Bloat](https://img.shields.io/badge/Dependencies-Zero%203rd--Party-F59E0B)]()

---

## Overview & Visual Modes

InternetMeter lives unobtrusively on your desktop as an elegant floating HUD, an ultra-compact ribbon, or an expandable top-edge **Notch Mode**, displaying real-time physical network throughput, gaming health diagnostics, and per-app bandwidth usage.

<table>
  <tr>
    <td align="center" valign="top" width="50%">
      <strong>Floating Full HUD</strong><br/>
      <sub>Real-time throughput, dual sparklines &amp; session totals</sub><br/><br/>
      <img src="assets/mode-full-hud.png" alt="Floating Full HUD" width="351" />
    </td>
    <td align="center" valign="top" width="50%">
      <strong>Process Network Inspector</strong><br/>
      <sub>Kernel ETW live/cumulative per-app attribution (<code>Ctrl+Shift+P</code>)</sub><br/><br/>
      <img src="assets/mode-process-inspector.png" alt="Full HUD with Process Inspector expanded" width="351" />
    </td>
  </tr>
  <tr>
    <td align="center" valign="top">
      <strong>Expandable Notch Mode</strong><br/>
      <sub>Top-edge hover/click drawer with sparkline cards &amp; quick links</sub><br/><br/>
      <img src="assets/mode-notch-expanded.png" alt="Expandable Notch Mode" width="420" />
    </td>
    <td align="center" valign="middle">
      <strong>Resting Notch &amp; Micro Ribbon</strong><br/>
      <sub>Minimal always-visible pills — tear off or re-dock by dragging</sub><br/><br/>
      <img src="assets/mode-notch-resting.png" alt="Top-edge Notch Resting Pill" width="181" /><br/>
      <sub><b>Notch Resting</b> (<code>Ctrl+Shift+N</code>)</sub><br/><br/>
      <img src="assets/mode-compact-ribbon.png" alt="Compact Micro Ribbon" width="166" /><br/>
      <sub><b>Compact Micro Ribbon</b> (<code>Ctrl+Shift+D</code>)</sub>
    </td>
  </tr>
</table>

---

## Running Permissions: Standard User vs. Administrator

InternetMeter works immediately without elevation. Run as **Standard User** for everyday monitoring, or as **Administrator** when you need exact per-application bandwidth attribution:

| Feature / Aspect | Standard User (Default) | Administrator (Elevated) |
|---|---|---|
| **Live Speeds, Sparklines & Display Modes** | Full support (`Full HUD`, `Micro Ribbon`, `Notch`, `Ghost Mode`) | Full support |
| **Ping, Jitter & Bufferbloat Grading** | Full support | Full support |
| **24h Bandwidth Analytics & Monthly Data Cap** | Full support | Full support |
| **Windows Startup (`--autostart`)** | Starts silently on login with no UAC prompt | Requires UAC elevation when switching to Admin mode |
| **Per-App Attribution Engine** | Fallback heuristic using process I/O counters on open sockets | Exact Kernel ETW TCP/UDP packet events (`Microsoft-Windows-Kernel-Network`) |
| **Winsock, Kernel & Protected Processes** | Unobservable bursts (e.g., `Speedtest.exe`, services) group into `System / Unattributed (Needs Admin)` | Attributed accurately per executable (`ExePaths`, icons, uptime) |
| **Inline Process Inspector (`▾ Apps` / `Ctrl+Shift+P`)** | Prompts to **Restart as Admin** before expanding | Expands immediately with live & cumulative top apps |
| **Application Data Usage Report** | Shows `Standard Mode (Partial)` banner with **Restart as Admin** button | Complete per-app totals across `Current Session`, `Today (24h)`, `This Month`, and `1 Year` |
| **Recommended For** | Live speed HUD, gaming ping diagnostics, 24h charts & quota tracking | Accurate per-app traffic audits and long-term usage reports |

---

## Flagship Capabilities

### 1. 🎮 Gaming & VoIP Network Health Monitor
Transforms the classic ping indicator into a live competitive gaming diagnostic suite:
- **RFC 3550 Interarrival Jitter Smoothing**: Calculates packet delay variance in real-time:
  $$J_i = J_{i-1} + \frac{|D(i-1, i)| - J_{i-1}}{16}$$
- **Rolling Packet Loss Tracker**: 20-sample sliding window calculating drop percentages ($0.0\%$ to $100\%$).
- **Bufferbloat Early Warning Engine**: Detects queue saturation under heavy traffic loads ($\ge 2.5\text{ MB/s}$), color-coding the ping badge and surfacing delay penalties in the diagnostic flyout card (`⚠ High Queue Saturation`).
- **Composite Quality Grading**: Automatic benchmark grades (**A+ Esports Ready**, **A**, **B**, **C**, **D**, **F**).
- **Interactive Flyout Card**: Clicking or hovering on the ping badge reveals a telemetry diagnostic flyout card.

### 2. 📊 Monthly Data Cap & Hotspot Quota Alerts
Ideal for metered broadband, cellular 4G/5G hotspots, and remote work tethering:
- **Leap-Safe Billing Cycles**: Automatically calculates cycle boundaries handling months with 28, 29, 30, or 31 days and leap years.
- **HUD Progress Gauge**: Compact progress bar with dynamic threshold coloring (Emerald `#10B981` $\to$ Amber `#F59E0B` $\to$ Crimson `#EF4444`).
- **Tiered Action Center Toast Notifications**: Dispatches native Windows balloon notifications at configurable Warning (`50%–90%`, default `80%`), Critical (`85%–99%`, default `95%`), and Exceeded (`100%`) consumption thresholds with single-fire deduplication.
- **Dedicated Configuration Modal**: Quick presets (`25 GB` to `2 TB`), reset day slider ($1 - 31$), and live cycle date calculation preview.

### 3. 📈 Rolling 24-Hour Detailed Bandwidth Analytics Window
Dedicated high-resolution vector visualization window:
- **Persisted Live 1 Hz Ring Buffer**: 86,400-sample rolling buffer (up to 24 hours at 1 Hz) persisted locally to `%APPDATA%\InternetMeter\bandwidth_timeline.bin` across restarts and Admin relaunches, with live 1 Hz updates and time-aligned X-axis plotting.
- **Multi-Resolution Timeframes**: Switch smoothly between `5m`, `15m`, `30m`, `1h`, `6h`, and `24h` (with peak-preserving pixel bucketing for smooth multi-hour rendering).
- **Interactive Crosshair Scrubber**: Hover over the graph to inspect exact throughput, timestamps, and the top transmitting application active at that precise second.
- **Hero Metrics**: Peak download throughput, peak upload throughput, total moved volume, and average rates.
- **Instant CSV Export**: One-click RFC 4180 CSV export dumped directly to Downloads folder.

### 4. 🔍 Process Network Inspector & Historical Journal
- **Kernel ETW Per-App Tracking**: Uses native Win32 ETW (`Microsoft-Windows-Kernel-Network` when running as Administrator) to accurately measure per-process TCP/UDP send & receive bytes without third-party drivers, with automatic standard-user fallback. Expanding the **Apps** / Process Inspector drawer (`▾ Apps` or `Ctrl+Shift+P`) without admin privileges prompts to relaunch as Administrator for accurate ETW tracking.
- **Top Transmitting Applications**: Real-time per-process socket attribution showing the top 4 applications with native process executable icons.
- **Live vs Cumulative Toggles**: Toggle between instantaneous throughput and cumulative session transfer (`MB`/`GB`).
- **Traffic Usage Report Window**: Live-updating (`1s` refresh) searchable journal across **`Current Session`**, **`Today (24h)`**, **`This Month`**, and **`1 Year`**, featuring an **Active Time** column (live OS `Process.StartTime` in Current Session, `—` when closed, persisted daily active duration in historical views), **sortable columns** (`Application`, `Active Time`, `Download`, `Upload`, `Total`, `Share` with stacked DL/UL bars), TB-scale formatting, historical executable icon/path recovery, double-click or hover button to locate the executable in Explorer, **Reset Session** / **Clear History...** controls, and CSV export (`Uptime_Seconds,Formatted_Uptime`).

### 5. 🎨 Designer Themes & UI Scaling
- **Five Curated Palettes** *(WCAG AA accessible text & status badge contrast, plus keyboard focus and Windows Narrator `AutomationProperties` support)*:
  - **Emerald & Sky (Default)**: `#10B981` download $\downarrow$ with `#38BDF8` upload $\uparrow$ on deep `#0D0F18` OLED slate.
  - **Cyberpunk Neon**: Electric `#F43F5E` (Hot Magenta $\downarrow$) and `#06B6D4` (Cyan $\uparrow$).
  - **Monochrome Stealth**: Crisp `#F8FAFC` typography with muted `#8494AB` slate accents.
  - **Solar Amber**: Warm `#F59E0B` (Amber $\downarrow$) and `#EAB308` (Gold $\uparrow$) blue-light reduction setup.
  - **Light (Daylight)**: Clean `#F8FAFC` daylight surface with `#059669` download $\downarrow$, `#0284C7` upload $\uparrow$, and high-contrast `#0F172A` slate typography across all HUD panels, menus, and modal windows.
- **Proportional UI Scaling**: Scales proportionally across high-DPI displays (`242.0 px` base HUD width):
  - `85% (Compact)` ($205.7\text{ px}$ width)
  - `100% (Standard)` ($242.0\text{ px}$ width)
  - `125% (Large)` ($302.5\text{ px}$ width)
  - `150% (Extra Large)` ($363.0\text{ px}$ width)

### 6. 👻 Ghost Mode, Display Modes & Screen Edge Snapping
- **Expandable Notch Mode (`Ctrl+Shift+N`)**: Docks flush along the top edge of any monitor as a minimal pill showing live `↓`/`↑` speeds (and optional ping/quota badges), expanding smoothly on hover (configurable via **Appearance → Expand Notch on Hover**) or click to reveal dual sparkline cards, adapter/unit controls, data-cap progress, session stats, quick links, and Process Inspector. Drag it left or right anywhere along the top edge—or across monitors—use **Display Mode → Center Notch** to re-center anytime, or drag it down away from the top area to preview and detach directly into **Compact Ribbon Mode**.
- **Compact Micro Ribbon Mode (`Ctrl+Shift+D`)**: Collapses down to an ultra-thin 20px horizontal status pill; dragging either the **Compact Ribbon** or **Full HUD** flush to the top edge of any monitor previews the Notch silhouette and snaps it into **Notch Mode**.
- **Click-Through Ghost Mode (`Ctrl+Shift+G`)**: Passes mouse clicks cleanly through to underlying full-screen games, IDEs, and browsers.
- **Screen Edge Magnetic Snapping**: Snaps Full and Compact modes to monitor edges and sits cleanly above the Windows Taskbar within working area boundaries.

### 7. 🔄 On-Demand Release Update Checker
- **Manual Check in About (`About InternetMeter...`)**: Click **Check for Updates** to query GitHub Releases (`api.github.com`) for a newer published tag compared to the installed version (`v3.0.1`).
- **One-Click Release Link**: Displays inline status (`You're up to date`, `Update available: vX.Y.Z`, or `No published releases found yet.`) and surfaces a **View / Download Release ↗** button that opens the validated `https://github.com` release page in your browser—with zero background polling.

---

## Global Keyboard Shortcuts

| Shortcut | Action | Description |
|---|---|---|
| <kbd>Ctrl</kbd> + <kbd>Shift</kbd> + <kbd>D</kbd> | **Toggle Compact Ribbon** | Switch between Full HUD and 20px Micro Ribbon |
| <kbd>Ctrl</kbd> + <kbd>Shift</kbd> + <kbd>N</kbd> | **Toggle Notch Mode** | Switch between expandable top-edge Notch Mode and prior layout |
| <kbd>Ctrl</kbd> + <kbd>Shift</kbd> + <kbd>G</kbd> | **Toggle Ghost Mode** | Enable/disable click-through transparency |
| <kbd>Ctrl</kbd> + <kbd>Shift</kbd> + <kbd>P</kbd> | **Toggle Process Inspector** | Expand/collapse the top applications panel |

---

## Architecture & Tech Stack

```mermaid
flowchart TD
    subgraph UI ["Presentation Layer (WPF / Win32)"]
        MW["MainWindow.xaml (Full HUD, Micro Ribbon, Notch & Tray Menu)"]
        URW["UsageReportWindow.xaml (Session & Historical Journal)"]
        BAW["BandwidthAnalyticsWindow.xaml (Vector Graph)"]
        DCW["DataCapConfigWindow.xaml (Quota Dialog)"]
        ABW["AboutWindow.xaml & AboutDetailsWindow.xaml (App Info, Updates & Specs)"]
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
        RHS["RollingHistoryService (86,400s Persisted 24h Buffer)"]
        DCS["DataCapService (Leap-Safe Quota & Alerts)"]
        ASS["AutoStartService (Win32 Registry HKCU)"]
        STS["SettingsService (%APPDATA% JSON Store)"]
        UCS["UpdateCheckService (On-Demand GitHub Releases Check)"]
    end

    UI --> VM
    UI --> TJS
    ABW --> UCS
    VM --> Services
    PNS --> ENM
```

- **Runtime**: [.NET 8.0-windows](https://dotnet.microsoft.com/download/dotnet/8.0)
- **Framework**: Windows Presentation Foundation (WPF) with native Win32 P/Invoke interop
- **Testing**: xUnit with 192 automated tests in [`Tests/`](Tests/)
- **Zero Third-Party Runtime Packages**: Self-contained architecture using built-in .NET 8 BCL/WPF and Win32 P/Invoke for a minimal runtime footprint.

---

## Building & Running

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

# Publish framework-dependent release executable (recommended helper closes any running publish\InternetMeter.exe first)
.\build.bat

# Or publish a standalone, self-contained single-file portable executable (no .NET runtime required on target PC)
.\build-standalone.bat

# Or publish directly via dotnet CLI
dotnet publish InternetMeter.csproj -c Release -r win-x64 --self-contained false -o publish
```

The framework-dependent build is placed at `publish/InternetMeter.exe`, and the standalone single-file build is placed at `publish/standalone/InternetMeter.exe`.

---

## Configuration & Data Storage

All user configurations and persistent historical traffic logs are stored in:
```
%APPDATA%\InternetMeter\
├── settings.json           # User preferences, themes, scale, data cap, hotkeys
├── usage_history.json      # Daily aggregated traffic journal by process
├── bandwidth_timeline.bin  # Persisted 24-hour 1 Hz rolling bandwidth timeline
└── crash.log               # Global unhandled exception diagnostics (when errors occur)
```

### Privacy
- **100% Local Data**: InternetMeter collects no analytics, telemetry, or personal data—settings, usage history, timeline samples, and crash logs never leave your machine.
- **Minimal Outbound Traffic**: Background traffic consists solely of optional ICMP echo pings to the configured target host (`1.1.1.1` by default) when **Show Ping Latency** is enabled. Clicking **Check for Updates** in the About window performs an on-demand HTTPS request to GitHub Releases (`api.github.com`)—never silently in the background.
- **In-App Data Deletion**: Use **Clear History...** in the Traffic Usage Report window to wipe saved traffic history and the rolling bandwidth timeline, or **Reset All Saved Data...** in the tray/context menu to clear history, timeline data, crash logs, and settings back to defaults.

---

## Author & Developer

- **Lead Developer**: **Lex**
- **GitHub**: [@iamlexxx](https://github.com/iamlexxx)
- **Official Repository**: [https://github.com/iamlexxx/InternetMeter](https://github.com/iamlexxx/InternetMeter)

---

## Credits & Open-Source Acknowledgments

While the shipping `InternetMeter` executable relies solely on the built-in .NET 8 BCL and Windows Win32 APIs (zero third-party runtime packages), this project builds upon the following open-source repositories, test tooling, and open standards:

| Project / Standard | Usage | Repository / Source | License |
|---|---|---|---|
| **.NET Runtime & WPF** | Application runtime, networking BCL, and WPF UI framework | [dotnet/runtime](https://github.com/dotnet/runtime) · [dotnet/wpf](https://github.com/dotnet/wpf) | MIT License |
| **xUnit.net** | Automated unit & UI test framework in [`Tests/`](Tests/) | [xunit/xunit](https://github.com/xunit/xunit) | Apache 2.0 |
| **Coverlet** | Code coverage instrumentation for test runs in [`Tests/`](Tests/) | [coverlet-coverage/coverlet](https://github.com/coverlet-coverage/coverlet) | MIT License |
| **Microsoft Test SDK** | .NET test host runner integration in [`Tests/`](Tests/) | [microsoft/vstest](https://github.com/microsoft/vstest) | MIT License |
| **IETF RFC 3550 & RFC 4180** | RTP interarrival jitter estimator and standard CSV export formatting | IETF Open Specifications | Open Standard |

---

## License & Disclaimer

This project is open source and licensed under the [MIT License](LICENSE).

> **Disclaimer:** This software is shared freely as open source and is provided **"AS IS"** without warranty of any kind. **Use it at your own risk** — the author is not liable for any system issues, network telemetry inaccuracies, data loss, or damages resulting from running this software on your device.

