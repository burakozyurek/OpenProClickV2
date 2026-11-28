# OpenProClickV2

Standalone, zero-bloatware Windows System Tray & Hardware Control Center for the **Razer Pro Click V2** (2.4GHz Wireless & Wired USB-C). Communicates directly with the mouse over native Windows HID Feature Reports (`hid.dll` / `setupapi.dll`) with **no Razer Synapse** or background services required.

## Features
- **Live Battery Telemetry**: Reads hardware battery percentage, raw fuel-gauge ADC (`0–255`), internal Li-Po voltage (`mV` / `V`), charging state, and saves **Last Charged** date & time.
- **Polling Rate & Display Sync**: Switch between `125 Hz`, `250 Hz` (default), `500 Hz`, and `1000 Hz`, or sync desktop polling rate to your monitor's refresh rate.
- **Event-Driven Game Boost**: Automatically switches to `1000 Hz` when any game is active (Steam, Epic, GOG, Xbox, Riot, Unreal/Unity, Fullscreen 3D, or custom `.exe` list) and restores `250 Hz` on exit with `0%` idle CPU.
- **DPI & 5 Onboard Stages**: Adjust active DPI (`100–30,000 DPI`) and flash all 5 onboard DPI stages.
- **Onboard Button Remapping**: Remap **Thumb Side Buttons (4 & 5)** and **Scroll Wheel Tilt (Left & Right)** to Horizontal Scroll, Vertical Scroll, Browser Back/Forward, Page Up/Down, Home/End, Arrow Keys, Volume Up/Down, Track Prev/Next, or Browser Zoom (`Ctrl + Numpad -/+`), with a **Reverse** toggle.
- **Chroma RGB & Power Saving**: Configure Chroma effect, color, brightness (`0–100%`), automatic Red RGB alert below low-battery threshold, idle sleep timeout (`1–15 min`), and Windows **Auto-Start** / **Start Minimized**.
- **Ultra-Lightweight**: ~`4.5 MB` RAM working set, `0%` idle CPU, `0 MB` dedicated VRAM when minimized to the system tray.

## Build from Source

### Windows
```powershell
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe /optimize+ /out:RazerProClickV2Tray.exe /r:System.dll,System.Drawing.dll,System.Windows.Forms.dll RazerProClickV2Tray.cs
```

### macOS (Apple Silicon / ARM64)
Requires Xcode Command Line Tools (`xcode-select --install`) on macOS 13+:
```bash
cd macos
chmod +x build_macos_arm64.sh
./build_macos_arm64.sh
open OpenProClickV2.app
```
> **Note:** On first launch, if macOS blocks HID access, grant permission under **System Settings → Privacy & Security → Input Monitoring** for `OpenProClickV2.app`. You can also download the prebuilt `OpenProClickV2-macos-arm64.zip` artifact from the **Actions** tab on GitHub.

