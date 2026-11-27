# Govee H617A SignalRGB Addon

This repository contains the SignalRGB addon and a Windows controller for the Govee H617A Bluetooth LE strip.

## Recommended installation

Download **H617AController-Setup.exe** from the latest GitHub Actions build artifact or a GitHub Release.

The installer:
- Installs the controller to Program Files
- Bundles a self-contained Windows x64 app (no separate .NET runtime installation)
- Adds a Start Menu shortcut
- Optionally creates a Desktop shortcut
- Adds Windows sign-in Startup (enabled by default)
- Offers to launch the controller after installation
- Removes its Startup shortcut when uninstalled

The controller starts BLE auto-discovery, connects to the known H617A Bluetooth address when available, and listens for SignalRGB UDP color packets on loopback port 18766. It automatically retries BLE discovery if the strip is unavailable.

## Manual / portable option

Download **H617AController-Windows-x64-Portable.zip**, extract it, and run `H617AController.exe`. The included `Install-H617A-Autostart.ps1` can create/remove a per-user Startup shortcut.

## SignalRGB addon

Keep `H617A.js` and `H617A.qml` in:

`%USERPROFILE%\Documents\WhirlwindFX\Plugins\`

SignalRGB sends UDP JSON packets to `127.0.0.1:18766`. The controller handles BLE directly; the old PowerShell relay is no longer required.

## Logs

Controller logs:

`%LOCALAPPDATA%\H617AController\app.log`

## Security

The SignalRGB UDP listener binds only to loopback (`127.0.0.1`), not the LAN or internet.
