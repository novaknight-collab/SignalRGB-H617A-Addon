# SignalRGB H617A Addon

A SignalRGB network addon intended to control a Govee H617A LED strip through the local **H617AController** TCP-to-BLE bridge.

## Architecture

```
SignalRGB
   |  RGB frame (TCP)
   v
127.0.0.1:18765
   |
   v
H617AController.exe
   |  Bluetooth LE
   v
Govee H617A LED strip
```

The addon does not implement Bluetooth LE. The existing controller application remains responsible for BLE connectivity and device communication.

## Bridge protocol

The controller listens on `127.0.0.1:18765` and accepts newline-delimited JSON packets:

```json
{"type":"rgb","r":255,"g":0,"b":0}
```

RGB channel values are integers from 0 through 255.

## Current status

**Early development / unverified in SignalRGB.**

The addon files are a first integration draft based on SignalRGB's network-addon layout. In particular, the TCP module import, socket event names, device discovery lifecycle, and controller-announcement behavior must be checked against the installed SignalRGB runtime before this can be considered installable.

## Local setup

1. Build and run `H617AController.exe`.
2. Confirm the TCP listener is available at `127.0.0.1:18765`.
3. Install the addon files using the SignalRGB community-addon workflow appropriate to your SignalRGB version.
4. Check the SignalRGB logs for the `[H617A]` messages.
5. Verify that SignalRGB can change the strip color.

## Repository layout

- `H617A.js` — SignalRGB addon implementation
- `H617A.qml` — addon panel UI
- `README.md` — setup and protocol notes

## Important

This repository does not include the H617AController executable or any Bluetooth keys. Do not commit private keys, API tokens, or local machine credentials.
