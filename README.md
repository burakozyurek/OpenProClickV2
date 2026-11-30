# OpenProClickV2

Standalone, zero-bloatware Hardware Control Center & Battery Monitor for the **Razer Pro Click V2** and **Razer Pro Click V2 Vertical** across **Windows**, **macOS (Apple Silicon & Intel)**, and **Linux** — with **no Razer Synapse**, **no OpenRazer daemon**, and **zero background bloatware**.

## Supported Platforms & Connection Types

| Connection Type | Hardware IDs | Supported Capabilities |
| :--- | :--- | :--- |
| **Wired USB-C** *(Highest Priority)* | `VID_1532` & `PID_00D0` / `0x00C7` | **100% Full Control**: Live battery `%`, raw ADC, voltage (`mV`), charging state, Last Charged timestamp, Polling Rate (`125–1000 Hz`), Display Refresh Sync, Game Boost (`1000 Hz`), Active DPI + 5 Onboard Stages, Thumb & Wheel Tilt Flash Remapping, Idle Sleep, Low-Battery Threshold, Chroma RGB + Brightness + Low-Bat Red Alert |
| **2.4GHz HyperSpeed Wireless** | `VID_1532` & `PID_00D1` / `0x00C8` | **100% Full Control**: Identical hardware feature set to Wired USB-C; automatically yields to Wired USB-C when charging cable is plugged in |
| **Bluetooth LE (BT 1 / 2 / 3)** | Standard BLE HOGP (`0x1812` / `0x180F`) | **Live OS Battery `%` + Onboard Flash Profile**: Reads live Bluetooth GATT battery percentage natively on Windows, macOS, and Linux. *(Note: Razer's 90-byte vendor USB feature report protocol is hardware-disabled over BLE by mouse firmware; polling rate is fixed by BLE at ~`125–133 Hz`, while your flashed DPI stages, button remaps, and sleep timeout remain active in onboard memory.)* |

---

## Core Features Across Windows, macOS & Linux
- **Live Battery Telemetry**: Hardware fuel-gauge percentage, raw ADC (`0–255`), internal Li-Po cell voltage (`mV` / `V`), charging indicator, and persisted **Last Charged** date & time (`yyyy-MM-dd HH:mm`).
- **Polling Rate & Display Refresh Sync**: Switch between `125 Hz`, `250 Hz` (default), `500 Hz`, and `1000 Hz`, or automatically match your monitor's refresh rate (including ProMotion on MacBook Pro).
- **Event-Driven Game Boost (`0%` Idle CPU)**: Automatically maximizes to `1000 Hz` when a game is active in the foreground and restores your desktop rate on exit, with smart exclusions for desktop/media apps (Wallpaper Engine, Photos, browsers, media players), custom `+ Add Game` / `Exclude App` lists, and optional non-intrusive OSD notifications when Game Boost activates or disables.
- **DPI Sensitivity & 5 Onboard Stages**: Fine-tune `100–30,000 DPI` and flash all 5 hardware DPI stages (`Stage 1`–`Stage 5`).
- **Onboard Hardware Button Remapping**: Flash **Thumb Side Buttons (4 & 5)** and **Scroll Wheel Tilt (Left & Right)** to Horizontal Scroll, Vertical Scroll, Browser Back/Forward, Page Up/Down, Home/End, Arrow Keys, Volume Up/Down, Track Prev/Next, or Browser Zoom (`Cmd -/+` on macOS, `Ctrl + Numpad -/+` on Windows/Linux), with a **Reverse** toggle.
- **Chroma Underglow & Power Management**: Configure Chroma RGB (`Off`, `Spectrum Cycling`, `Wave`, `Static Color`, `Breathing Color`), custom color picker, brightness (`0–100%`), automatic **Red RGB Low-Battery Alert**, idle sleep timeout (`1–15 min`), **Auto-Start**, and **Start Minimized**.

---

## Build & Run Instructions

### 1. Windows (`x64` / `ARM64` — Zero Dependencies)
Uses the built-in Windows `.NET Framework 4.x` C# compiler (`csc.exe` — preinstalled on Windows 10/11):
```powershell
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe /optimize+ /win32icon:assets\icons\app.ico /resource:assets\icons\icon-256.png,OpenProClickV2.icon256.png /resource:assets\icons\titlebar.ico,OpenProClickV2.titlebar.ico /resource:assets\icons\bg-mouse.jpg,OpenProClickV2.bg.jpg /out:RazerProClickV2Tray.exe /r:System.dll,System.Drawing.dll,System.Windows.Forms.dll RazerProClickV2Tray.cs
.\RazerProClickV2Tray.exe --gui
```

### 2. macOS (`Apple Silicon ARM64` & `Intel x86_64` Universal `.app`)
Uses direct `IOUSBDeviceInterface` Endpoint 0 control transfers (`macos/razer_usb.c`) so **no Input Monitoring permission** is required for USB/2.4GHz control, with `IOHIDDevice` fallback and `IORegistry` Bluetooth LE battery support.

Requires Xcode Command Line Tools (`xcode-select --install`) on macOS 13+:
```bash
cd macos
chmod +x build_macos_arm64.sh

# Build Universal Binary (Apple Silicon arm64 + Intel x86_64):
./build_macos_arm64.sh universal

# Or build Apple Silicon (arm64) only:
./build_macos_arm64.sh arm64

# Launch Control Center GUI:
open OpenProClickV2.app --args --gui
```
> **Quarantine Note (Downloaded Prebuilt `.zip`):** If macOS Gatekeeper warns about an unsigned app downloaded from GitHub Releases, run:
> `xattr -dr com.apple.quarantine OpenProClickV2.app`

### 3. Linux (`x86_64` & `ARM64` — Ubuntu / Debian / Fedora / Arch)
Uses Linux `/dev/hidraw*` `HIDIOCSFEATURE` / `HIDIOCGFEATURE` ioctls and `/sys/class/power_supply` for Bluetooth LE:
```bash
cd linux
chmod +x install_linux.sh
./install_linux.sh

# Launch GUI Control Center:
openproclickv2 --gui

# Or query telemetry via CLI:
openproclickv2 --status
```
