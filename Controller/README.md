# H617A Controller

Windows WPF application for BLE control of the Govee H617A strip.

The controller:
- Scans for the BLE device named `Govee_H617A`
- Connects to its GATT service and characteristic
- Sends the H617A BLE command packets
- Provides the local TCP bridge consumed by the SignalRGB relay

## TCP bridge

- Listen address: `127.0.0.1`
- Port: `18765`
- Protocol: newline-delimited UTF-8 JSON
- RGB packet: `{"type":"rgb","r":255,"g":0,"b":128}`

The bridge only binds to loopback.

## Build locally

On Windows with the .NET 10 SDK and Windows Desktop targeting support:

```powershell
dotnet publish .\H617AController.csproj -c Release -r win-x64 --self-contained false -p:UseAppHost=true -o .\publish
```

The GitHub Actions workflow builds this project and packages the published output as a ZIP artifact.

## Source layout

This folder contains only the project source required for a clean build. Old backup source files such as `MainWindow.xaml_old.cs` are intentionally excluded to avoid duplicate class/member compiler errors.
