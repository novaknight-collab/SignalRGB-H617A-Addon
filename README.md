# Govee H617A SignalRGB Addon

This repository contains the SignalRGB addon and a Windows controller for the Govee H617A Bluetooth LE strip. The current controller receives SignalRGB data directly and automatically connects to the strip.

## How the current version connects

```
SignalRGB addon (H617A.js)
       |
       | UDP JSON: 127.0.0.1:18766
       v
H617AController.exe
       |
       | Bluetooth LE / GATT
       v
Govee H617A LED strip
```

The controller now contains the UDP listener and BLE auto-discovery. **The separate PowerShell relay is no longer required** with the current build. The older `Start-H617A-Relay.ps1` file remains in the repository for compatibility with previous builds only.

## Download the Windows controller

GitHub Actions builds the Windows x64 controller on each push to `main`.

1. Open the repository's **Actions** tab.
2. Select **Build Windows Controller** and open the latest successful run.
3. Download the `H617AController-Windows-x64` artifact.
4. Extract the complete ZIP into `C:\Tools\H617AController` (or another folder of your choice). Keep all files together.
5. Run `H617AController.exe`.

The app is framework-dependent and requires the **.NET 10 Windows Desktop Runtime x64**.

## Automatic connection and Windows startup

On launch, the controller listens for SignalRGB UDP data on `127.0.0.1:18766` and continuously scans for the known H617A Bluetooth address. When the strip advertises, the controller connects automatically. If the strip is powered off or unavailable, discovery keeps retrying.

To launch the controller automatically each time you sign in to Windows, run the included installer once from the extracted folder:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File ".\Install-H617A-Autostart.ps1"
```

This creates a shortcut in your Windows Startup folder for the current user. It does not require administrator access. To remove automatic startup later, run:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File ".\Install-H617A-Autostart.ps1" -Remove
```

The controller window will open at sign-in so its connection status is visible. The BLE connection and SignalRGB listener run inside that one application.

## Initial setup / upgrade from the relay version

1. Stop the old relay window with **Ctrl+C**.
2. Close the old `H617AController.exe`.
3. Download and extract the latest controller build.
4. Run the new `H617AController.exe`. It will start BLE discovery automatically.
5. Keep the existing `H617A.js` and `H617A.qml` plugin files in:
   `%USERPROFILE%\Documents\WhirlwindFX\Plugins\`
6. Set up automatic startup using the command above.

The SignalRGB addon remains the same. It continues to send loopback UDP packets to port `18766`; no PowerShell relay window is needed with the updated controller.

## Repository contents

- `Controller/` — Windows WPF/BLE controller, automatic discovery, direct UDP input, and startup installer
- `H617A.js` — SignalRGB addon
- `H617A.qml` — SignalRGB addon panel
- `Start-H617A-Relay.ps1` — legacy relay for older controller builds
- `.github/workflows/build-controller.yml` — Windows x64 build and artifact workflow

## Network and security notes

The SignalRGB UDP listener binds only to `127.0.0.1:18766`. It is not exposed to the local network or internet. The legacy TCP bridge also binds only to `127.0.0.1:18765`.
