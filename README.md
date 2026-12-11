<div align="center">
  <img src="Assets/onyxcolor-logo.png" alt="OnyxColor Logo" width="84" />
  <h1>OnyxColor — Universal Digital Vibrance Setter &amp; Display Color Engine</h1>
  <p><strong>Modern open-source VibranceGUI alternative &amp; Windows display color calibration tool (0–300% Digital Vibrance).</strong></p>
  <p>
    <strong>English</strong> · <a href="README.tr.md">Türkçe</a> · <a href="README.es.md">Español</a>
  </p>
  <p>
    Works on <strong>NVIDIA</strong>, <strong>AMD Radeon</strong>, and <strong>Intel</strong> GPUs (desktop &amp; laptops) via native Windows graphics APIs.<br />
    Pure black minimalist interface · 0–300% Digital Vibrance · Zero-FPS-Loss Per-Monitor Hardware Isolation · 16-Bit LUT · DDC/CI · ~5 MB RAM · 0% Idle CPU
  </p>

  <p>
    <a href="https://github.com/0x10e/OnyxColor/releases/latest">
      <img src="https://img.shields.io/github/v/release/0x10e/OnyxColor?style=flat-square&color=18181f&labelColor=09090c" alt="Latest Release" />
    </a>
    <img src="https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011-18181f?style=flat-square&labelColor=09090c" alt="Windows 10/11" />
    <img src="https://img.shields.io/badge/GPU-NVIDIA%20%C2%B7%20AMD%20%C2%B7%20Intel-18181f?style=flat-square&labelColor=09090c" alt="GPU Agnostic" />
    <img src="https://img.shields.io/badge/Languages-8%20Languages-18181f?style=flat-square&labelColor=09090c" alt="8 Languages" />
    <img src="https://img.shields.io/badge/License-MIT-18181f?style=flat-square&labelColor=09090c" alt="MIT License" />
  </p>

  <br />
  <img src="docs/images/onyxcolor-launch.gif" alt="OnyxColor Launch Preview" width="860" />
</div>

---

## Why OnyxColor? (VibranceGUI Alternative for Every GPU)

Built-in GPU control panels and legacy vibrance tools like VibranceGUI lock saturation behind vendor-specific drivers (often breaking on Intel laptops, AMD updates, or dual-monitor setups), cap Digital Vibrance at 100%/200%, or lack real display calibration. **OnyxColor** is a lightweight, zero-injection **Digital Vibrance setter and display color engine** built directly on native Windows graphics APIs (`Magnification.dll`, `gdi32.dll`, `dxva2.dll`, `dxgi.dll`) so every Windows 10/11 PC—**NVIDIA, AMD, or Intel**—gets 0–300% saturation, per-monitor and per-game-window isolation, adaptive dark-scene brightening, 16-bit hardware LUTs, and monitor DDC/CI control with virtually zero resource usage.

### OnyxColor vs. VibranceGUI vs. GPU Control Panels

| Feature | **OnyxColor** | VibranceGUI | NVIDIA / AMD / Intel Panels |
| --- | :---: | :---: | :---: |
| **Works on NVIDIA + AMD + Intel (incl. Laptops)** | ✅ Universal (DWM + LUT) | ⚠️ NVIDIA & AMD (no Intel / some laptops) | ❌ Vendor-locked |
| **Digital Vibrance Range** | **0% – 300%** | Driver cap (100% NV / 200% AMD) | Driver cap |
| **Per-Monitor & Game-Monitor Isolation** | ✅ Hardware CSC + 16-bit LUT (0 FPS loss) | ⚠️ Per-display (driver-dependent) | ⚠️ Per-display |
| **Adaptive Dark-Scene Brightening (Black Equalizer)** | ✅ Real-time + Manual 16-bit LUT | ❌ | ⚠️ Monitor-only |
| **16-Bit Hardware Gamma, RGB & Filmic S-Curve** | ✅ Full | ❌ | ⚠️ Basic |
| **Installed Game Auto-Detection (Steam / Epic / Riot)** | ✅ Official icons & zero-CPU hook | ⚠️ Manual list / process picker | ⚠️ Heavy suite |
| **Custom Hotkeys for Your Saved Profiles** | ✅ Any key / combo | ❌ | ❌ |
| **Physical Monitor Brightness & Contrast (DDC/CI)** | ✅ With backup & factory reset | ❌ | ❌ |
| **8 Accessibility Color Filters (FPS, Colorblind, etc.)** | ✅ Instant | ❌ | ❌ |
| **Background Resource Usage** | **~5 MB RAM · 0.0% CPU** | Lightweight | 150–500 MB |
| **Open Source & Auto-Updates** | ✅ MIT + GitHub Auto-Updates | ✅ Open Source (`juv/vibranceGUI`) | ❌ Closed source |

- **GPU-Agnostic, Zero-FPS-Loss Engine** — Uses per-monitor GPU hardware display color (`AMD ADL` / `NVIDIA NVAPI`, zero overlay windows, native 180Hz/360Hz+, Exclusive Fullscreen support), native DWM 5×5 GPU color matrices (`Magnification.dll` for extended >200% vibrance & filters), per-monitor 16-bit hardware LUTs (`gdi32.dll`), DXVA2 DDC/CI (`dxva2.dll`), and DXGI (`dxgi.dll`).
- **Clean GPU Override & Restoration** — While OnyxColor is active, it overrides existing GPU driver LUT and color matrix curves so driver profiles never clash. Disabling or exiting OnyxColor restores your exact pre-launch GPU driver settings.
- **Anti-Cheat Safe (Zero Injection)** — Never injects DLLs, never hooks DirectX/Vulkan/OpenGL, and never touches game memory. Safe for Counter-Strike 2 (VAC), VALORANT (Vanguard), Apex Legends / Fortnite (EAC), and Call of Duty.
- **Ultra-Low Footprint** — Releases visual surfaces and trims its working set when minimized to the taskbar tray (**~5 MB working set RAM**, **0.0% idle CPU**, zero polling).
- **8 Built-in Languages** — Automatically matches your Windows system language (**English, Türkçe, Español, Deutsch, Français, Português, Русский, 日本語**) with instant live switching in Settings.

---

## Download & Quick Start

1. Download **`OnyxColor.exe`** from the [**Latest Release**](https://github.com/0x10e/OnyxColor/releases/latest).
2. Run `OnyxColor.exe` (requires [.NET 8 Windows Desktop Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/8.0)).
3. Close or minimize to keep running silently in the taskbar tray. Left-click opens the window; right-click opens the custom obsidian quick menu.

---

## What Each Setting Does

### 1. Color & Digital Vibrance (`Color` Tab)

| Setting | Range | What It Does |
| --- | --- | --- |
| **Digital Vibrance (Saturation)** | `0% – 300%` | Rec.709 luminance-preserving saturation boost inside the Windows DWM GPU compositor. `100%` is neutral, `200%` matches NVIDIA's cap, and `300%` unlocks extended gaming vibrancy without shifting neutral grays. |
| **Brightness** | `-50% – +50%` | Additive luminance offset across RGB channels. |
| **Contrast** | `50% – 200%` | Midpoint-pivoted (`0.5`) contrast scaling. |
| **Hardware Gamma (16-bit LUT)** | `0.40 – 2.80` | 256-entry 16-bit curve written directly to your monitor's hardware LUT (`SetDeviceGammaRamp`). |
| **Color Temperature (Kelvin)** | `2500K – 10000K` | Planckian white balance normalized to exact D65 (`6500K`). |
| **Hue Shift** | `-180° – +180°` | Luminance-preserving color wheel rotation. |
| **Tint (Green / Magenta)** | `-50 – +50` | Green/magenta white-point tint balance. |
| **Blue Light Filter** | `0% – 100%` | Smooth short-wavelength blue light reduction for late-night comfort. |
| **Automatic Dark-Scene Brightening (Adaptive)** | `On / Off` + `15%–100%` | Real-time low-overhead dark-scene analyzer that smoothly boosts 16-bit LUT shadows only when you enter dark rooms/areas and eases back to 0% in bright scenes. |
| **Manual Dark-Area Brightening & Range** | `0%–100%` / `15%–75%` | Fine-tunes constant shadow lift and midtone reach directly in the 16-bit hardware LUT without washing out highlights. |

> **Tip:** Double-click any slider to reset it instantly. Hold **"Hold: Original Screen"** in the right panel for live before/after comparison.

### 2. Per-Channel RGB & Tone Curve (`RGB & Curve` Tab)

| Setting | Range | What It Does |
| --- | --- | --- |
| **Shadow Boost (Black Equalizer)** | `-30 – +30` | Smoothly lifts dark shadows inside the 16-bit hardware LUT while pinning highlights for better visibility in dark scenes. |
| **Filmic S-Curve Contrast** | `-30 – +30` | Applies a smoothstep S-curve in the hardware LUT for richer depth without clipping. |
| **Black Level / White Level** | `-20%..+20%` / `70%..100%` | Adjusts shadow floor and white ceiling directly in the LUT. |
| **Red / Green / Blue Gamma** | `0.40 – 2.80` | Per-channel hardware 1D LUT curves rendered live on the right-side tone graph. |
| **Red / Green / Blue Gain & Offset** | `0%..200%` / `-30%..+30%` | Independent per-channel white-point gain and shadow lift. |

### 3. Dedicated Game Detection (`Games` Tab)

- **Installed-Only Game Discovery & Open File Location** — Click **`Detect Games`** in the dedicated **`Games`** tab to scan **only physically installed** Steam, Epic Games, and Riot Games titles with verified `.exe` paths, official high-res icons, and a 1-click **`Open File Location`** button. Uninstalled titles and non-game tools are automatically filtered out.
- **Window-Only Game Isolation** — Enable **`Apply Only to Game Window`** (on by default) so Digital Vibrance and color settings apply strictly to the active game's window rectangle via click-through DWM Magnification, leaving secondary monitors and other desktop windows completely untouched.
- **Active Only When a Game Is Open** — Enable **`Active only when a game is open`** to keep your normal desktop colors untouched and activate OnyxColor exclusively while one of your configured games is running in the foreground.
- **No Forced Presets** — Built-in color modes stay clean and neutral (`Default`, `Vivid`, `Ultra Vivid`, `Dark Boost`, `Cinema`, `Night Comfort`, `Mono`). Detected games remain unconfigured until you click **`Tune`** to create a personal profile for that game.
- **Zero-CPU Auto-Switch** — Powered by Win32 `SetWinEventHook(EVENT_SYSTEM_FOREGROUND)` (0% idle CPU). Applies your tuned profile when the game gains focus and restores your desktop profile on Alt+Tab.
- **Custom Taskbar Tray Menu** — Right-clicking the system tray icon shows your **Auto Game Detection** switch, your configured games with their real icons, quick presets, startup toggle, and exit.

### 4. Multi-Monitor, Safe DDC/CI & Filters (`Display & Filters` Tab)

- **Target Monitor Selection** — Choose all monitors in sync for 16-bit LUT, or target a specific physical monitor for DDC/CI hardware control.
- **Physical Monitor Control (DDC/CI — Brightness & Contrast)** — Cleanly controls physical backlight brightness and hardware contrast over the display cable (`dxva2.dll`) on the selected monitor without ever touching risky panel color firmware registers.
- **Automatic Hardware Backup, Staged Save & Factory Reset** — Automatically backs up your monitor's original brightness and contrast to `%LOCALAPPDATA%\OnyxColor\monitor-backups.json`. Moving sliders stages edits without spamming the monitor bus; click **`Save & Apply`** to commit, **`Restore Backup`** to revert, or **`Factory Reset`** to restore physical monitor picture/color defaults.
- **Color Filters** — Normal, **Enemy Highlight (FPS)**, Monochrome, Invert, Sepia, Protanopia, Deuteranopia, and Tritanopia assists — all work immediately on screen even when `Active only when a game is open` is enabled.

### 5. Organized Local Storage (`%LOCALAPPDATA%\OnyxColor`)

- All configuration is stored cleanly in `%LOCALAPPDATA%\OnyxColor` across separate atomic JSON files (`settings.json`, `games.json`, `profiles.json`, `monitor-backups.json`) with a 1-click **`Open Folder`** button in Settings.

### 6. Customizable Per-Mode Hotkeys & Settings (`Hotkeys` & `Settings` Tabs)

- **Assign Any Key to Your Saved Profiles** — Save your own custom profiles with **`+ Save`**, then open the **`Hotkeys`** tab, click **`Assign`** next to any of your profiles (`Default`, `My Competitive`, `My Night`, etc.), and press any key or combo (`Alt + 1`, `Alt + 2`, `F8`) to switch live in-game.
- **Customizable Action Shortcuts** — Rebind Toggle Active/Original (`Ctrl + Alt + V`), Cycle Your Profiles (`Ctrl + Alt + P`), Digital Vibrance ±15% (`Ctrl + Alt + ↑ / ↓`), and Reset (`Ctrl + Alt + R`) to any keys you prefer.
- **Automatic GitHub Updates on Startup** — Checks `0x10e/OnyxColor` GitHub Releases once on launch (0% idle CPU), verifies the Windows executable, atomically updates `OnyxColor.exe`, and restarts seamlessly. Both startup check and auto-install can be toggled in Settings.
- **Language** — Automatic Windows OS language detection + manual switcher across 8 languages.
- **Startup & Background** — Start with Windows (`HKCU\...\Run` with `--minimized`), keep running in tray on close, restore original GPU colors on exit, in-game OSD pill, and LUT protection.

---

## Screenshots

<table>
  <tr>
    <td width="50%"><img src="docs/images/screenshot-color.png" alt="Color & Adaptive Dark-Area Brightening" /><br /><sub><strong>Color &amp; Adaptive Dark Boost</strong> — 0–300% vibrance &amp; automatic dark-scene brightening</sub></td>
    <td width="50%"><img src="docs/images/screenshot-games.png" alt="Dedicated Games Tab with Official Icons" /><br /><sub><strong>Dedicated Games Tab</strong> — Steam/Epic/Riot discovery with official icons &amp; per-game profiles</sub></td>
  </tr>
  <tr>
    <td width="50%"><img src="docs/images/screenshot-rgb.png" alt="RGB & Tone Curve" /><br /><sub><strong>RGB &amp; Tone Curve</strong> — S-Curve &amp; per-channel 16-bit LUT calibration</sub></td>
    <td width="50%"><img src="docs/images/screenshot-hotkeys.png" alt="Customizable Saved Profile Hotkeys" /><br /><sub><strong>Custom Hotkeys</strong> — Bind any key to switch between your saved profiles</sub></td>
  </tr>
  <tr>
    <td width="50%"><img src="docs/images/screenshot-display.png" alt="Display & Filters" /><br /><sub><strong>Display &amp; Filters</strong> — Per-monitor LUT, serialized DDC/CI &amp; color filters</sub></td>
    <td width="50%"><img src="docs/images/screenshot-settings.png" alt="Settings & GitHub Auto-Updates" /><br /><sub><strong>Settings &amp; Auto-Updates</strong> — 8 languages, startup &amp; automatic GitHub Releases updater</sub></td>
  </tr>
  <tr>
    <td colspan="2" align="center"><img src="docs/images/screenshot-tray.png" alt="Custom Taskbar Tray Menu" width="250" /><br /><sub><strong>Custom Obsidian Taskbar Tray Menu</strong> — Game detection toggle, official game icons &amp; quick presets</sub></td>
  </tr>
</table>

---

## Frequently Asked Questions (FAQ)

### How is OnyxColor different from VibranceGUI?
Both projects are open source and anti-cheat safe, but while VibranceGUI relies on vendor-specific NVIDIA/AMD driver APIs (leaving out Intel GPUs and many laptops) and focuses strictly on saturation, **OnyxColor** uses native Windows DWM 5×5 GPU matrices and 16-bit hardware LUTs so it works universally across **NVIDIA, AMD Radeon, and Intel (including laptops)**, unlocks **0–300% Digital Vibrance**, isolates saturation to **only the active game window or a single monitor**, and adds **real-time adaptive dark-scene brightening**, **16-bit RGB/Gamma calibration**, **installed game auto-detection with icons**, **DDC/CI monitor brightness & contrast with backup**, **8 color filters**, **custom profile hotkeys**, and **automatic GitHub Releases updates**.

### Does Digital Vibrance work on AMD and Intel laptops?
Yes. Because OnyxColor uses native Windows DWM 5×5 GPU color composition (`Magnification.dll`) and 16-bit display LUTs (`gdi32.dll`), it works identically on NVIDIA GeForce, AMD Radeon, Intel UHD/Iris/Arc, and hybrid Optimus/MUX laptops.

### Is OnyxColor safe with VAC, Vanguard, Easy Anti-Cheat, and BattlEye?
Yes. OnyxColor never injects code into games, never hooks DirectX/Vulkan/OpenGL, and never reads game memory. It only communicates with standard Windows display and window-focus APIs.

### Can I apply vibrance to only one monitor or only when a game is open?
Yes. Pick your target monitor directly in the top header bar to isolate both the 5×5 color matrix and 16-bit LUT to that single screen, and enable **Active only when a game is open** + **Apply Only to Game Window** in the **Games** tab so desktop and secondary screens remain completely untouched.

---

## Build from Source

Requires **.NET 8 SDK** on Windows 10/11:

```powershell
git clone https://github.com/0x10e/OnyxColor.git
cd OnyxColor
dotnet publish OnyxColor.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```

## License

[MIT License](LICENSE)
