# Govee H617A SignalRGB Addon

This repository contains the Windows BLE controller, its SignalRGB addon, and the local relay between them.

## How the pieces connect

```
SignalRGB addon (H617A.js)
       |
       | UDP JSON: 127.0.0.1:18766
       v
Start-H617A-Relay.ps1
       |
       | TCP JSON lines: 127.0.0.1:18765
       v
H617AController.exe
       |
       | Bluetooth LE / GATT
       v
Govee H617A LED strip
```

SignalRGB's TCP module did not load in the tested plugin runtime, so the addon uses SignalRGB's UDP feature. The PowerShell relay forwards those local datagrams to the TCP bridge built into the Windows controller application. The relay does **not** handle BLE.

## Download the Windows controller

The repository includes the controller source under `Controller/`. GitHub Actions builds it on each push to `main`.

1. Open the repository's **Actions** tab.
2. Select **Build Windows Controller** and open the latest successful run.
3. Download the `H617AController-Windows-x64` artifact.
4. Extract the ZIP as a complete folder. Keep the EXE, DLLs, and JSON files together.
5. Run `H617AController.exe`.

The app is framework-dependent and requires the **.NET 10 Windows Desktop Runtime x64**.

For a tagged version such as `v0.1.0`, the workflow also attaches the ZIP to the GitHub Release.

## Run the complete setup

1. Launch `H617AController.exe`.
2. In the controller window, click **Scan**, select `Govee_H617A`, and click **Connect**.
3. Open a second PowerShell window in this repository and run:
   ```powershell
   .\Start-H617A-Relay.ps1
   ```
   Leave it running. It listens on UDP port `18766` and forwards to the controller's TCP listener on port `18765`.
4. Copy `H617A.js` and `H617A.qml` into:
   `%USERPROFILE%\Documents\WhirlwindFX\Plugins\`
5. Restart SignalRGB and inspect the logs for `[H617A]` messages.
6. Test a solid color before trying animated effects.

If PowerShell blocks the relay script, allow it only for the current PowerShell session:
```powershell
Set-ExecutionPolicy -Scope Process Bypass
.\Start-H617A-Relay.ps1
```

## Repository contents

- `Controller/` — clean Windows WPF/BLE controller source and project file
- `H617A.js` — SignalRGB network addon
- `H617A.qml` — SignalRGB addon panel
- `Start-H617A-Relay.ps1` — loopback UDP-to-TCP relay
- `.github/workflows/build-controller.yml` — Windows x64 build and artifact workflow

## Development notes

The current SignalRGB addon and relay are an integration draft and still require end-to-end validation in the installed SignalRGB version. The Windows controller source preserves the existing BLE implementation and localhost TCP bridge.

The relay binds only to `127.0.0.1:18766`; the controller bridge listens only on `127.0.0.1:18765`. Do not expose either port to the public internet.
