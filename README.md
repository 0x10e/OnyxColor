<div align="center">
  <img src="Assets/onyxcolor-logo.png" alt="OnyxColor Logo" width="84" />
  <h1>OnyxColor</h1>
  <p><strong>Universal, zero-overhead display color &amp; gaming vibrance engine for Windows.</strong></p>
  <p>
    Works on <strong>NVIDIA</strong>, <strong>AMD</strong>, and <strong>Intel</strong> GPUs using native Windows graphics APIs.<br />
    Pure black minimalist interface · 0–300% Digital Vibrance · Auto Game Detection · ~5 MB RAM · 0% Idle CPU
  </p>

  <p>
    <a href="https://github.com/0x10e/OnyxColor/releases/latest">
      <img src="https://img.shields.io/github/v/release/0x10e/OnyxColor?style=flat-square&color=18181f&labelColor=09090c" alt="Latest Release" />
    </a>
    <img src="https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011-18181f?style=flat-square&labelColor=09090c" alt="Windows 10/11" />
    <img src="https://img.shields.io/badge/GPU-NVIDIA%20%C2%B7%20AMD%20%C2%B7%20Intel-18181f?style=flat-square&labelColor=09090c" alt="GPU Agnostic" />
    <img src="https://img.shields.io/badge/Languages-EN%20%C2%B7%20TR%20%C2%B7%20ES-18181f?style=flat-square&labelColor=09090c" alt="Languages" />
    <img src="https://img.shields.io/badge/License-MIT-18181f?style=flat-square&labelColor=09090c" alt="MIT License" />
  </p>

  <br />
  <img src="docs/images/onyxcolor-launch.gif" alt="OnyxColor Launch Preview" width="860" />
</div>

---

## Why OnyxColor?

Built-in GPU control panels lock color features behind vendor-specific drivers, cap saturation early, or require heavy background suites. **OnyxColor** talks directly to native Windows display and composition APIs so every Windows PC—whether NVIDIA, AMD, or Intel—gets full color calibration, extended 300% Digital Vibrance, per-game profiles, and hardware monitor controls with virtually zero system overhead.

- **GPU-Agnostic Engine** — Runs on any Windows 10/11 graphics adapter via DWM 5×5 GPU color matrices (`Magnification.dll`), per-monitor 16-bit hardware LUTs (`gdi32.dll`), DXVA2 DDC/CI (`dxva2.dll`), and DXGI (`dxgi.dll`).
- **Clean GPU Override & Restoration** — While OnyxColor is active, it takes full control of display LUT and color matrix transforms so conflicting GPU driver profiles do not stack on top. Turning OnyxColor off or exiting restores your exact pre-launch GPU driver LUT and color matrix.
- **Ultra-Low Footprint** — Releases visual surfaces and trims its working set when sent to the system tray (**~5 MB working set RAM**, **0.0% idle CPU**, zero background polling).

---

## Download & Quick Start

1. Download **`OnyxColor.exe`** from the [**Latest Release**](https://github.com/0x10e/OnyxColor/releases/latest).
2. Run `OnyxColor.exe` (requires [.NET 8 Windows Desktop Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/8.0), already pre-installed on most modern Windows setups).
3. Close or minimize the window to keep it running silently in the taskbar tray. Left-click the tray icon to open the window; right-click for the custom dark quick menu.

---

## What Each Setting Does

### 1. Color & Digital Vibrance (`Color` Tab)

| Setting | Range | What It Does |
| --- | --- | --- |
| **Digital Vibrance (Saturation)** | `0% – 300%` | Rec.709 luminance-preserving saturation boost directly inside the Windows DWM GPU compositor. `100%` is neutral, `200%` matches NVIDIA's maximum, and `300%` unlocks extreme competitive gaming saturation without shifting neutral grays. |
| **Exposure (EV)** | `-1.00 – +1.00 EV` | Photographic exposure multiplier (`2^EV`) applied linearly before saturation and tone adjustments. |
| **Brightness** | `-50% – +50%` | Additive luminance shift across all RGB channels. |
| **Contrast** | `50% – 200%` | Midpoint-pivoted (`0.5`) contrast scaling that expands or softens tonal separation cleanly. |
| **Hardware Gamma (16-bit LUT)** | `0.40 – 2.80` | Writes a 256-entry 16-bit curve directly to your monitor's hardware LUT (`SetDeviceGammaRamp`) for smooth midtone brightening or darkening. |
| **Color Temperature (Kelvin)** | `2500K – 10000K` | Planckian locus white balance normalized to exact D65 (`6500K`). Lower values warm the screen; higher values cool it. |
| **Hue Shift** | `-180° – +180°` | Rotates color hues around the neutral gray axis while preserving perceived luminance. |
| **Tint (Green / Magenta)** | `-50 – +50` | Corrects panel green or magenta casts. |
| **Blue Light Filter** | `0% – 100%` | Smoothly attenuates short-wavelength blue output for late-night comfort. |

> **Tip:** Double-click any slider or its label to instantly reset that parameter to its neutral default. Hold **"Hold to Compare Original"** at the bottom-right to preview your untouched screen at any time.

---

### 2. Per-Channel RGB & Tone Curve (`RGB & Curve` Tab)

| Setting | Range | What It Does |
| --- | --- | --- |
| **Shadow Boost (FPS Black Equalizer)** | `-30 – +30` | Smoothly lifts dark shadow regions inside the 16-bit hardware LUT while pinning highlights—reveals enemies in dark corners without washing out bright skies. |
| **Filmic S-Curve Contrast** | `-30 – +30` | Applies a smoothstep S-curve directly in the hardware LUT for richer depth without clipping black or white endpoints. |
| **Black Level / White Level** | `-20%..+20%` / `70%..100%` | Fine-tunes shadow floor lift and highlight ceiling roll-off. |
| **Red / Green / Blue Gamma** | `0.40 – 2.80` | Independent hardware 1D LUT gamma curve per primary channel, visualized live on the right-side tone graph. |
| **Red / Green / Blue Gain** | `0% – 200%` | Per-channel white-point multiplier in the 5×5 GPU matrix. |
| **Red / Green / Blue Offset (Lift)** | `-30% – +30%` | Per-channel shadow bias adjustment. |

---

### 3. Installed Game Auto-Discovery & Per-Game Profiles (`Games` Tab)

- **Automatic Game Scanner (`Scan Installed Games`)** — Scans **Steam** (all library drives via `libraryfolders.vdf` & `appmanifest_*.acf`), **Epic Games** (`Manifests/*.item`), **Riot Games** (VALORANT, League of Legends), and Windows Registry to list your installed games automatically.
- **Zero-CPU Auto-Switching** — Uses Win32 `SetWinEventHook(EVENT_SYSTEM_FOREGROUND)` instead of polling loops. The moment a configured game gains focus, OnyxColor applies its assigned preset or custom profile; Alt-Tabbing back immediately restores your Desktop profile.
- **Per-Game Custom Settings (`Custom` Button)** — Click **`Custom`** on any game row to tune a dedicated personal color profile (0–300% Vibrance, Gamma, Black Equalizer, RGB, Filters) exclusively for that game.
- **Minimal In-Game OSD** — Non-activating, click-through (`WS_EX_TRANSPARENT | WS_EX_NOACTIVATE`) top-right pill notifies you of profile or vibrance changes without ever stealing focus from games.
- **Running Window & `.exe` Picker** — Add any open application or custom `.exe` in two clicks.

---

### 4. Multi-Monitor, Physical DDC/CI & Filters (`Display & Filters` Tab)

- **Target Monitor Selection** — Apply hardware 16-bit LUT curves and DDC/CI commands to all displays in sync or to a specific monitor (detected with real EDID friendly name, resolution, and refresh rate).
- **Hardware Backlight & Contrast (DDC/CI)** — Directly adjusts physical monitor backlight brightness and OSD contrast over the display cable (`dxva2.dll`) on DDC/CI-capable monitors.
- **Color Filters & Accessibility** — Includes **Enemy Highlight (FPS)**, **Monochrome**, **Invert**, **Sepia**, and daltonization assists for **Protanopia**, **Deuteranopia**, and **Tritanopia**.

---

### 5. Settings, Startup, Language & Tray (`Settings` Tab)

- **Automatic Language Detection (`TR / EN / ES`)** — Detects your Windows display language automatically on first launch (`Türkçe`, `English`, or `Español`), with an instant live language switcher in Settings.
- **Start with Windows** — Registers cleanly under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` with `--minimized` (no administrator elevation required).
- **Custom Obsidian Taskbar Menu** — Right-clicking the system tray icon opens a custom dark WPF popup menu for instant preset switching, active toggle, reset, startup toggle, and exit.
- **Preset Save / Import / Export** — Save unlimited custom presets and share or back them up as `.json` files.
- **In-Game LUT Guard** — Optionally re-asserts your hardware gamma LUT if fullscreen games reset display ramps.

---

## Global In-Game Hotkeys

| Shortcut | Action |
| --- | --- |
| `Ctrl + Alt + V` | Toggle OnyxColor Active / Bypass (Original Screen) |
| `Ctrl + Alt + P` | Cycle through built-in & custom presets live |
| `Ctrl + Alt + ↑` | Increase Digital Vibrance by `+15%` (up to `300%`) |
| `Ctrl + Alt + ↓` | Decrease Digital Vibrance by `-15%` (down to `0%`) |
| `Ctrl + Alt + R` | Reset all color adjustments to Default |

---

## Screenshots

<table>
  <tr>
    <td width="50%"><img src="docs/images/screenshot-color.png" alt="Color & Digital Vibrance Tab" /><br /><sub><strong>Color &amp; Digital Vibrance</strong> — 0–300% vibrance, live LUT curve &amp; swatches</sub></td>
    <td width="50%"><img src="docs/images/screenshot-rgb.png" alt="RGB & Tone Curve Tab" /><br /><sub><strong>RGB &amp; Tone Curve</strong> — Black Equalizer, S-Curve &amp; per-channel gamma</sub></td>
  </tr>
  <tr>
    <td width="50%"><img src="docs/images/screenshot-games.png" alt="Games Auto-Discovery Tab" /><br /><sub><strong>Games Auto-Discovery</strong> — Steam/Epic/Riot scanner &amp; per-game custom profiles</sub></td>
    <td width="50%"><img src="docs/images/screenshot-display.png" alt="Display, DDC/CI & Filters Tab" /><br /><sub><strong>Display &amp; Filters</strong> — Per-monitor LUT, DDC/CI backlight &amp; FPS/accessibility filters</sub></td>
  </tr>
  <tr>
    <td width="65%"><img src="docs/images/screenshot-settings.png" alt="Settings & Language Tab" /><br /><sub><strong>Settings</strong> — Auto-detected TR/EN/ES language, startup &amp; live resource diagnostics</sub></td>
    <td width="35%" align="center"><img src="docs/images/screenshot-tray.png" alt="Custom System Tray Popup Menu" width="230" /><br /><sub><strong>Custom Taskbar Tray Menu</strong></sub></td>
  </tr>
</table>

---

## Architecture

```text
OnyxColor/
├── Native/                 # Zero-dependency Win32 & Graphics P/Invoke bindings
│   ├── MagnificationApi.cs # DWM 5×5 GPU color matrix (Magnification.dll)
│   ├── GammaRampApi.cs     # Per-monitor 16-bit hardware LUT (gdi32.dll)
│   ├── DdcCiApi.cs         # Physical monitor backlight/contrast (dxva2.dll)
│   ├── DxgiApi.cs          # Hardware GPU enumeration via DXGI COM vtable
│   ├── DisplayDiscoveryApi.cs # EDID friendly names, resolution & Hz (QueryDisplayConfig)
│   └── DwmAndWindowApi.cs  # Win11 dark chrome, hotkeys & working-set memory trim
├── Engine/                 # Color math & hardware orchestration
│   ├── ColorMatrixBuilder.cs
│   ├── GammaRampBuilder.cs
│   └── ColorEngine.cs
├── Services/               # Background lifecycle, game detection & i18n
│   ├── GameScannerService.cs   # Steam / Epic / Riot / Registry scanner
│   ├── GameDetectorService.cs  # Event-driven 0% CPU foreground hook
│   ├── Loc.cs                  # Automatic & live TR / EN / ES localization
│   ├── StartupService.cs       # HKCU Run startup management
│   ├── HotkeyService.cs        # Background message-only global hotkeys
│   ├── SingleInstanceService.cs
│   ├── SettingsStore.cs        # Atomic JSON config & preset import/export
│   └── TrayService.cs
└── UI/                     # Minimalist obsidian WPF interface & custom tray popup
```

---

## Build from Source

Requires **.NET 8 SDK** on Windows 10/11:

```powershell
# Clone repository
git clone https://github.com/0x10e/OnyxColor.git
cd OnyxColor

# Build Release
dotnet build OnyxColor.csproj -c Release

# Publish single-file executable
dotnet publish OnyxColor.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```

---

## License

Released under the [MIT License](LICENSE).
