# AccessoriesStat

A lightweight Windows 11 System Tray utility to monitor battery levels and connection status for Bluetooth keyboards, mice, headphones, and other paired accessories.

## Features

- **Bluetooth Battery Monitoring:** Reads battery levels for Bluetooth Classic and BLE devices via Windows PnP (`DEVPKEY_Device_BatteryLevel`) with direct WinRT GATT Battery Service (`0x180F`) fallback.
- **Live System Tray Icons:** Pin any device to display its own live battery icon directly in the Windows System Tray — choose between color-coded **numeric percentage** or **mini battery bar** styles.
- **Windows 11 Flyout UI:** Auto Dark/Light theme, connected devices on top, collapsible disconnected devices section below, custom nicknames, and quick Bluetooth settings link.
- **Low-Battery Notifications:** Native Windows notifications when a connected device drops to or below your configured threshold.
- **Start with Windows:** Optional auto-start via `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`.

## Build & Publish

Requires [.NET 10 SDK](https://dotnet.microsoft.com/) on Windows 10/11.

```powershell
# Build
dotnet build -c Release

# Publish portable single-file executable to ./publish/AccessoriesStat.exe
dotnet publish -c Release -r win-x64 -o publish
```
