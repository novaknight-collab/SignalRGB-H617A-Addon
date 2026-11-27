# SignalRGB H617A Addon

SignalRGB network addon for the Govee H617A LED strip, using the existing local **H617AController** TCP-to-BLE application.

## Architecture

SignalRGB's TCP socket module has not been available in some plugin runtimes, including reports against the SignalRGB 2.5.x line. This addon therefore uses SignalRGB's supported UDP feature and a small loopback relay:

```
SignalRGB addon
   |  JSON RGB datagram
   v
UDP 127.0.0.1:18766
   |
   v
Start-H617A-Relay.ps1
   |  newline-delimited JSON over TCP
   v
TCP 127.0.0.1:18765
   |
   v
H617AController.exe
   |  Bluetooth LE
   v
Govee H617A LED strip
```

Bluetooth LE handling remains inside `H617AController.exe`. This addon and relay do not contain Bluetooth credentials or replace the controller.

## Bridge packet

The relay forwards compact JSON lines in this format:

```json
{"type":"rgb","r":255,"g":0,"b":0}
```

RGB channel values are integers from 0 through 255. The UDP relay listens only on loopback (127.0.0.1), not on the LAN.

## Files

- `H617A.js` — SignalRGB virtual network device and RGB sender
- `H617A.qml` — device panel instructions
- `Start-H617A-Relay.ps1` — local UDP-to-TCP forwarding process
- `README.md` — setup and protocol notes

## Windows setup

1. Make sure `H617AController.exe` is working and listening on `127.0.0.1:18765`.
2. Open PowerShell in the folder containing `Start-H617A-Relay.ps1`.
3. Run:
   ```powershell
   .\Start-H617A-Relay.ps1
   ```
   Leave that PowerShell window open while using SignalRGB.
4. Copy `H617A.js` and `H617A.qml` into the SignalRGB custom Plugins folder:
   `%USERPROFILE%\Documents\WhirlwindFX\Plugins\`
5. Restart SignalRGB and check its plugin/device logs for `[H617A]` messages.
6. Select the Govee H617A virtual device and test a solid color before trying animated effects.

If PowerShell blocks the script, use a process-scoped policy for that PowerShell session rather than changing the machine-wide execution policy:
```powershell
Set-ExecutionPolicy -Scope Process Bypass
.\Start-H617A-Relay.ps1
```

## Current status

**Initial integration draft — not yet validated in the user's SignalRGB installation.**

The implementation uses the UDP feature and a deferred virtual-controller registration pattern found in existing SignalRGB network addon examples. The plugin lifecycle and UDP datagram serialization still need an end-to-end test in SignalRGB 2.5.86.0 with the local relay and H617AController running.

## Safety and scope

The relay binds only to `127.0.0.1:18766` and forwards to `127.0.0.1:18765`. Do not expose either port to the public internet. The repository intentionally does not include the controller executable, Bluetooth keys, API tokens, or machine-specific secrets.
