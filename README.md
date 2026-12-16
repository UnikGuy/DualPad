# DualPad

A lightweight, native Windows (.NET 10 + WPF) controller hub inspired by DS4Windows for **PlayStation DualShock 4** and **DualSense** controllers.

## Features
- **Direct USB & Bluetooth HID:** Automatic hot-plug discovery for DualShock 4 (v1, v2, USB Adapter) and DualSense / DualSense Edge, with automatic Bluetooth extended-mode activation (`0x11` / `0x31`) for battery, gyro, accelerometer, and multi-touch touchpad.
- **Virtual Controller Emulation (ViGEmBus):** Output as a **Virtual Xbox 360** (broadest PC game compatibility) or **Virtual DualShock 4** (native PlayStation prompts & gameplay lightbar effects) directly from the high-frequency HID read thread.
- **Rumble & Lightbar Control:** In-game force feedback passthrough with strength scaling (`0%–150%`), in-game DS4 lightbar passthrough, custom RGB lightbar presets & sliders, and smooth **idle rainbow mode** that automatically yields to game lightbar colors.
- **Input Processing & Remapping:** Radial stick deadzones, anti-deadzones, sensitivity scaling, 4 response curves (`Linear`, `EnhancedPrecision`, `Quadratic`, `Aggressive`), axis inversion, trigger deadzones, and full digital button remapping.
- **JSON Profiles & Per-Game Auto-Profiles:** Save/load profiles in `%AppData%\DualPad\Profiles\` and automatically switch profiles when launching or focusing linked games.
- **Touchpad & Gyro Mouse:** Use the touchpad as a Windows mouse (1-finger drag, tap-to-click, 2-finger scroll, physical L/R click) and aim with Gyro-to-Mouse (`AlwaysOn`, `HoldL2`, `HoldR2`, `HoldL1`, `HoldR1`, `HoldTouchpad`).
- **Macros & Shift Modifiers:** Bind buttons or shift-combos to keyboard chords and timed sequences (`WIN+PRINTSCREEN`, `CTRL+SHIFT+S`, `SPACE,DELAY:80,E`).
- **Cemuhook UDP Motion Server (DSU):** Streams calibrated 6-axis gyro/accelerometer data on `127.0.0.1:26760` for emulators like Cemu, Dolphin, Ryujinx, and PCSX2.
- **System Tray Support:** Minimize cleanly to the Windows System Tray while gaming.

## Requirements
- Windows 10 / 11 (x64)
- [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/) (or .NET 10 SDK to build from source)
- [ViGEmBus](https://github.com/nefarius/ViGEmBus/releases) (`winget install ViGEm.ViGEmBus`) — required for Virtual Xbox 360 / DualShock 4 output
- [HidHide](https://github.com/nefarius/HidHide/releases) *(recommended)* — hides your physical controller from games to prevent double input (whitelist `DualPad.exe` in HidHide Configuration Client)

## Build & Run
```powershell
dotnet build DualPad.sln -c Release
dotnet run --project src\DualPad.App\DualPad.App.csproj
```
Or double-click `Launch-DualPad.bat`.

## Project Structure
- `src/DualPad.Core/` — HID discovery/polling, DS4 & DualSense parsers, output report builder (USB + Bluetooth CRC-32), ViGEmBus session, input processor, JSON profile store, foreground auto-profile monitor, touchpad/gyro mouse, macros, and DSU UDP server.
- `src/DualPad.App/` — Dark-themed WPF desktop UI and System Tray host.

## License
MIT — Copyright (c) 2026 **UnikGuy**. See [LICENSE](LICENSE).
