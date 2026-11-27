using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using WpfButton = System.Windows.Controls.Button;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Storage.Streams;

namespace H617AController;

public partial class MainWindow : Window
{
    private const string ServiceUuid = "00010203-0405-0607-0809-0a0b0c0d1910";
    private const string WriteUuid = "00010203-0405-0607-0809-0a0b0c0d2b11";
    private const ulong H617ABluetoothAddress = 0xEF4CC2464A61UL;
    private const int SignalRgbUdpPort = 18766;
    private BluetoothLEAdvertisementWatcher? watcher;
    private readonly ObservableCollection<DeviceItem> devices = new();
    private BluetoothLEDevice? bleDevice;
    private GattSession? gattSession;
    private GattCharacteristic? writeCharacteristic;
    private DateTime connectionStarted;
    private string lastCommandLabel = "(none)";
    private DateTime lastCommandTime;
    private bool suppressBrightness;
    private bool scanActive;
    private ulong? selectedAddress;
    private bool userRequestedDisconnect;
    private int recoveryInProgress;
    private readonly SemaphoreSlim writeGate = new(1, 1);
    private readonly SemaphoreSlim reconnectGate = new(1, 1);
    private CancellationTokenSource? brightnessDebounce;
    private DispatcherTimer? heartbeatTimer;
    private int heartbeatFailures;
    private TcpListener? rgbBridgeListener;
    private CancellationTokenSource? rgbBridgeCancellation;
    private DateTime lastBridgeColorSent = DateTime.MinValue;
    private byte[][]? lastSignalRgbSegments;
    private UdpClient? signalRgbUdp;
    private CancellationTokenSource? signalRgbUdpCancellation;
    private bool signalRgbFirstPacketLogged;
    private int autoConnectInProgress;
    private DateTime lastAutoConnectAttempt = DateTime.MinValue;
    private Forms.NotifyIcon? trayIcon;
    private bool exitRequested;

    // Govee LAN emulation for SignalRGB's built-in Govee network addon.
    private UdpClient? goveeDiscoveryUdp;
    private UdpClient? goveeControlUdp;
    private CancellationTokenSource? goveeUdpCancellation;
    private const int GoveeDiscoveryPort = 4001;
    private const int GoveeReplyPort = 4002;
    private const int GoveeControlPort = 4003;
    private const string EmulatedGoveeSku = "H617A";
    private const string EmulatedGoveeMac = "EF:4C:C2:46:4A:61";

    public MainWindow()
    {
        InitializeComponent();
        App.WriteLog("MAINWINDOW CONSTRUCTOR", "InitializeComponent completed.");
        Loaded += (_, _) =>
        {
            App.WriteLog("WINDOW LOADED", "MainWindow Loaded event fired.");
            StartAutoConnectDiscovery();
        };
        InitializeSystemTray();
        Closing += Window_Closing;
        StateChanged += Window_StateChanged;
        DeviceCombo.ItemsSource = devices;
        SceneCombo.ItemsSource = new[] { "Sunrise", "Sunset", "Rainbow" };
        SceneCombo.SelectedIndex = 0;
        suppressBrightness = true;
        BrightnessSlider.Value = 100;
        suppressBrightness = false;
        Log("Ready. Click Scan and select your Govee strip.");
        Log("Diagnostic log: " + App.GetLogPath());
        StartRgbBridge(); // Retained as a backwards-compatible local bridge.
        StartSignalRgbUdpListener();
        // TEMP: UDP Govee LAN emulation disabled for SignalRGB discovery isolation test.
        Closed += (_, _) =>
        {
            trayIcon?.Dispose();
            trayIcon = null;
            StopRgbBridge();
            StopSignalRgbUdpListener();
            StopGoveeLanEmulation();
            watcher?.Stop();
        };
    }

    private void InitializeSystemTray()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open H617A Controller", null, (_, _) => RestoreWindow());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitApplication());

        trayIcon = new Forms.NotifyIcon
        {
            Icon = System.Drawing.SystemIcons.Application,
            Text = "Govee H617A Controller",
            ContextMenuStrip = menu,
            Visible = true
        };
        trayIcon.DoubleClick += (_, _) => RestoreWindow();
        App.WriteLog("SYSTEM TRAY", "Tray icon initialized.");
    }

    private void Window_StateChanged(object? sender, EventArgs e)
    {
        if (WindowState == WindowState.Minimized)
            HideToTray();
    }

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        App.WriteLog("WINDOW CLOSING", $"Close requested. ExitRequested={exitRequested}");
        if (!exitRequested)
        {
            e.Cancel = true;
            HideToTray();
            return;
        }
    }

    private void HideToTray()
    {
        ShowInTaskbar = false;
        Hide();
        if (trayIcon != null)
        {
            trayIcon.Visible = true;
            trayIcon.ShowBalloonTip(1200, "Govee H617A Controller",
                "Controller is still running in the system tray.", Forms.ToolTipIcon.Info);
        }
        App.WriteLog("HIDDEN TO TRAY", "Window hidden; controller continues running.");
    }

    private void RestoreWindow()
    {
        ShowInTaskbar = true;
        Show();
        WindowState = WindowState.Normal;
        Activate();
        App.WriteLog("WINDOW RESTORED", "Controller window restored from tray.");
    }

    private void ExitApplication()
    {
        exitRequested = true;
        App.WriteLog("EXIT REQUEST", "Exit selected from system tray.");
        trayIcon?.Dispose();
        trayIcon = null;
        Close();
    }

    // Emulates the Govee LAN API so SignalRGB's built-in Govee addon can discover
    // this BLE-only H617A strip using the PC's LAN IP entered in its Check IP field.
    private void StartGoveeLanEmulation()
    {
        try
        {
            goveeUdpCancellation = new CancellationTokenSource();
            goveeDiscoveryUdp = new UdpClient(new IPEndPoint(IPAddress.Any, GoveeDiscoveryPort));
            goveeControlUdp = new UdpClient(new IPEndPoint(IPAddress.Any, GoveeControlPort));
            Log($"Govee LAN emulation listening on UDP {GoveeDiscoveryPort} (discovery) and {GoveeControlPort} (control).");
            _ = ReceiveGoveeDiscovery(goveeUdpCancellation.Token);
            _ = ReceiveGoveeControl(goveeUdpCancellation.Token);
        }
        catch (Exception ex)
        {
            Log("Govee LAN emulation failed to start: " + ex.Message);
            StopGoveeLanEmulation();
        }
    }

    private void StopGoveeLanEmulation()
    {
        try { goveeUdpCancellation?.Cancel(); } catch { }
        try { goveeDiscoveryUdp?.Close(); } catch { }
        try { goveeControlUdp?.Close(); } catch { }
        goveeDiscoveryUdp = null;
        goveeControlUdp = null;
        Log("Govee LAN emulation stopped.");
    }

    private async Task ReceiveGoveeDiscovery(CancellationToken token)
    {
        var socket = goveeDiscoveryUdp;
        if (socket == null) return;
        while (!token.IsCancellationRequested)
        {
            try
            {
                var received = await socket.ReceiveAsync(token);
                var raw = Encoding.UTF8.GetString(received.Buffer);
                Log($"Govee discovery request from {received.RemoteEndPoint}: {raw}");
                using var doc = JsonDocument.Parse(raw);
                var msg = doc.RootElement.GetProperty("msg");
                if (!msg.TryGetProperty("cmd", out var cmd) || cmd.GetString() != "scan") continue;

                var localIp = GetLocalIpForRemote(received.RemoteEndPoint.Address);
                var response = new
                {
                    msg = new
                    {
                        cmd = "scan",
                        data = new
                        {
                            ip = localIp,
                            device = EmulatedGoveeMac,
                            sku = EmulatedGoveeSku,
                            bleVersionHard = "",
                            bleVersionSoft = "",
                            wifiVersionHard = "1.0.0",
                            wifiVersionSoft = "1.0.0"
                        }
                    }
                };
                var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(response));
                using var reply = new UdpClient();
                await reply.SendAsync(bytes, new IPEndPoint(received.RemoteEndPoint.Address, GoveeReplyPort));
                Log($"Sent emulated Govee scan response to {received.RemoteEndPoint.Address}:{GoveeReplyPort} (IP {localIp}, SKU {EmulatedGoveeSku}).");
            }
            catch (OperationCanceledException) { break; }
            catch (ObjectDisposedException) { break; }
            catch (Exception ex) { if (!token.IsCancellationRequested) Log("Govee discovery error: " + ex.Message); }
        }
    }

    private async Task ReceiveGoveeControl(CancellationToken token)
    {
        var socket = goveeControlUdp;
        if (socket == null) return;
        while (!token.IsCancellationRequested)
        {
            try
            {
                var received = await socket.ReceiveAsync(token);
                var raw = Encoding.UTF8.GetString(received.Buffer);
                Log($"Govee LAN command from {received.RemoteEndPoint}: {raw}");
                using var doc = JsonDocument.Parse(raw);
                var msg = doc.RootElement.GetProperty("msg");
                string command = msg.GetProperty("cmd").GetString() ?? "";
                var data = msg.TryGetProperty("data", out var d) ? d : default;

                switch (command)
                {
                    case "turn":
                        if (data.TryGetProperty("value", out var power))
                            _ = SendPacket(0x01, new byte[] { power.GetInt32() != 0 ? (byte)1 : (byte)0 }, power.GetInt32() != 0 ? "LAN Power on" : "LAN Power off");
                        break;
                    case "brightness":
                        if (data.TryGetProperty("value", out var brightness))
                        {
                            int percent = Math.Clamp(brightness.GetInt32(), 1, 100);
                            byte rawBrightness = (byte)Math.Round(0x14 + (percent - 1) * (0xFE - 0x14) / 99.0);
                            _ = SendPacket(0x04, new byte[] { rawBrightness }, $"LAN Brightness {percent}%");
                        }
                        break;
                    case "colorwc":
                        if (data.TryGetProperty("color", out var color) &&
                            color.TryGetProperty("r", out var red) &&
                            color.TryGetProperty("g", out var green) &&
                            color.TryGetProperty("b", out var blue))
                        {
                            _ = SendColor((byte)Math.Clamp(red.GetInt32(), 0, 255),
                                          (byte)Math.Clamp(green.GetInt32(), 0, 255),
                                          (byte)Math.Clamp(blue.GetInt32(), 0, 255));
                        }
                        break;
                    case "devStatus":
                        var status = new { msg = new { cmd = "devStatus", data = new { onOff = writeCharacteristic != null ? 1 : 0, brightness = 100, color = new { r = 255, g = 255, b = 255 }, colorTemInKelvin = 0 } } };
                        var statusBytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(status));
                        using (var reply = new UdpClient())
                            await reply.SendAsync(statusBytes, new IPEndPoint(received.RemoteEndPoint.Address, GoveeReplyPort));
                        break;
                    default:
                        Log($"Unsupported emulated Govee command: {command}");
                        break;
                }
            }
            catch (OperationCanceledException) { break; }
            catch (ObjectDisposedException) { break; }
            catch (Exception ex) { if (!token.IsCancellationRequested) Log("Govee control error: " + ex.Message); }
        }
    }

    private static string GetLocalIpForRemote(IPAddress remoteIp)
    {
        try
        {
            using var probe = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            probe.Connect(new IPEndPoint(remoteIp, 4001));
            if (probe.LocalEndPoint is IPEndPoint local) return local.Address.ToString();
        }
        catch { }
        return "127.0.0.1";
    }

    // Local SignalRGB bridge backend. SignalRGB prototype clients send newline-delimited JSON over localhost TCP.
    // Protocol: {"type":"rgb","r":0-255,"g":0-255,"b":0-255}\n
    private void StartRgbBridge()
    {
        try
        {
            rgbBridgeCancellation = new CancellationTokenSource();
            rgbBridgeListener = new TcpListener(IPAddress.Loopback, 18765);
            rgbBridgeListener.Start();
            Log("SignalRGB local bridge listening on 127.0.0.1:18765.");
            _ = AcceptRgbBridgeClients(rgbBridgeCancellation.Token);
        }
        catch (Exception ex)
        {
            Log("SignalRGB bridge failed to start: " + ex.Message);
        }
    }

    private void StopRgbBridge()
    {
        try { rgbBridgeCancellation?.Cancel(); } catch { }
        try { rgbBridgeListener?.Stop(); } catch { }
        rgbBridgeListener = null;
        Log("SignalRGB bridge stopped.");
    }


    // SignalRGB sends newline-free JSON datagrams directly to this loopback listener.
    // This replaces the external PowerShell UDP-to-TCP relay.
    private void StartSignalRgbUdpListener()
    {
        try
        {
            signalRgbUdpCancellation = new CancellationTokenSource();
            signalRgbUdp = new UdpClient(new IPEndPoint(IPAddress.Loopback, SignalRgbUdpPort));
            Log($"SignalRGB direct UDP listener ready on 127.0.0.1:{SignalRgbUdpPort}.");
            _ = ReceiveSignalRgbUdp(signalRgbUdpCancellation.Token);
        }
        catch (Exception ex)
        {
            Log("SignalRGB direct UDP listener failed to start: " + ex.Message);
            StopSignalRgbUdpListener();
        }
    }

    private void StopSignalRgbUdpListener()
    {
        try { signalRgbUdpCancellation?.Cancel(); } catch { }
        try { signalRgbUdp?.Close(); } catch { }
        signalRgbUdp = null;
        signalRgbUdpCancellation = null;
    }

    private async Task ReceiveSignalRgbUdp(CancellationToken token)
    {
        var socket = signalRgbUdp;
        if (socket == null) return;

        while (!token.IsCancellationRequested)
        {
            try
            {
                var datagram = await socket.ReceiveAsync(token);
                using var document = JsonDocument.Parse(Encoding.UTF8.GetString(datagram.Buffer));
                var root = document.RootElement;
                if (!root.TryGetProperty("type", out var type)) continue;

                // Ignore packets while BLE is disconnected. Reset the segment cache so
                // the first frame after reconnect is reapplied to the physical strip.
                if (writeCharacteristic == null) { lastSignalRgbSegments = null; continue; }

                var now = DateTime.UtcNow;
                if ((now - lastBridgeColorSent).TotalMilliseconds < 75) continue;
                lastBridgeColorSent = now;

                if (!signalRgbFirstPacketLogged)
                {
                    signalRgbFirstPacketLogged = true;
                    Dispatcher.Invoke(() => Log("First SignalRGB UDP color packet received."));
                }

                if (type.GetString() == "rgb-segments" &&
                    root.TryGetProperty("colors", out var colorsElement) &&
                    colorsElement.ValueKind == JsonValueKind.Array)
                {
                    var colors = ParseSegmentColors(colorsElement);
                    if (colors != null) await SendSegmentColors(colors);
                }
                else if (type.GetString() == "rgb")
                {
                    byte r = ClampJsonByte(root, "r");
                    byte g = ClampJsonByte(root, "g");
                    byte b = ClampJsonByte(root, "b");
                    await SendColor(r, g, b);
                }
            }
            catch (OperationCanceledException) { break; }
            catch (ObjectDisposedException) { break; }
            catch (Exception ex)
            {
                if (!token.IsCancellationRequested)
                    Dispatcher.Invoke(() => Log("SignalRGB UDP receive error: " + ex.Message));
            }
        }
    }

    private static byte[][]? ParseSegmentColors(JsonElement array)
    {
        if (array.GetArrayLength() != 15) return null;
        var colors = new byte[15][];
        int index = 0;
        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Array || item.GetArrayLength() != 3) return null;
            colors[index++] = item.EnumerateArray().Select(v => (byte)Math.Clamp(v.GetInt32(), 0, 255)).ToArray();
        }
        return colors;
    }

    // H617A RGBIC segment-color command: the 15-bit mask selects segments.
    // Group changed segments sharing an RGB value into a single BLE write.
    private async Task SendSegmentColors(byte[][] colors)
    {
        if (colors.Length != 15 || colors.Any(c => c.Length != 3)) return;
        var changed = new List<int>();
        if (lastSignalRgbSegments == null)
            changed.AddRange(Enumerable.Range(0, 15));
        else
            for (int i = 0; i < 15; i++)
                if (!colors[i].SequenceEqual(lastSignalRgbSegments[i])) changed.Add(i);

        if (changed.Count == 0) return;
        lastSignalRgbSegments = colors.Select(c => c.ToArray()).ToArray();

        var groups = changed.GroupBy(i => $"{colors[i][0]},{colors[i][1]},{colors[i][2]}");
        foreach (var group in groups)
        {
            var indices = group.ToArray();
            byte r = colors[indices[0]][0], g = colors[indices[0]][1], b = colors[indices[0]][2];
            ushort mask = 0;
            foreach (int segment in indices) mask |= (ushort)(1 << segment);
            byte[] payload = { 0x15, 0x01, r, g, b, 0, 0, 0, 0, 0,
                (byte)(mask & 0xFF), (byte)((mask >> 8) & 0x7F) };
            await SendPacket(0x05, payload,
                $"SignalRGB segments [{string.Join(",", indices.Select(i => i + 1))}] #{r:X2}{g:X2}{b:X2}",
                25);
        }
    }

    private async Task AcceptRgbBridgeClients(CancellationToken token)
    {
        var listener = rgbBridgeListener;
        if (listener == null) return;
        while (!token.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await listener.AcceptTcpClientAsync(token); }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { if (!token.IsCancellationRequested) Log("Bridge accept error: " + ex.Message); break; }
            _ = HandleRgbBridgeClient(client, token);
        }
    }

    private async Task HandleRgbBridgeClient(TcpClient client, CancellationToken token)
    {
        using (client)
        {
            var remote = client.Client.RemoteEndPoint?.ToString() ?? "local client";
            Dispatcher.Invoke(() => Log("SignalRGB bridge client connected: " + remote));
            try
            {
                using var stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.UTF8);
                while (!token.IsCancellationRequested && client.Connected)
                {
                    var line = await reader.ReadLineAsync(token);
                    if (line == null) break;
                    try
                    {
                        using var doc = JsonDocument.Parse(line);
                        var root = doc.RootElement;
                        if (!root.TryGetProperty("type", out var type) || type.GetString() != "rgb") continue;
                        byte r = ClampJsonByte(root, "r"), g = ClampJsonByte(root, "g"), b = ClampJsonByte(root, "b");
                        // BLE writes are intentionally capped to roughly 10 updates/sec in this prototype.
                        var now = DateTime.UtcNow;
                        if ((now - lastBridgeColorSent).TotalMilliseconds < 90) continue;
                        lastBridgeColorSent = now;
                        _ = SendColor(r, g, b);
                    }
                    catch (Exception ex) { Dispatcher.Invoke(() => Log("Invalid bridge message: " + ex.Message)); }
                }
            }
            catch (Exception ex) { Dispatcher.Invoke(() => Log("SignalRGB bridge client error: " + ex.Message)); }
            finally { Dispatcher.Invoke(() => Log("SignalRGB bridge client disconnected.")); }
        }
    }

    private static byte ClampJsonByte(JsonElement root, string key)
    {
        if (!root.TryGetProperty(key, out var value) || !value.TryGetInt32(out int n)) return 0;
        return (byte)Math.Clamp(n, 0, 255);
    }


    // Keep scanning in the background until the known H617A advertises itself,
    // then connect automatically. If connection fails, resume discovery and retry.
    private void StartAutoConnectDiscovery()
    {
        if (writeCharacteristic != null || userRequestedDisconnect) return;

        try
        {
            watcher?.Stop();
            watcher = new BluetoothLEAdvertisementWatcher
            {
                ScanningMode = BluetoothLEScanningMode.Active
            };
            watcher.Received += AutoConnectWatcher_Received;
            watcher.Start();
            SetStatus("Searching for Govee H617A...");
            Log("Automatic BLE discovery active. Waiting for Govee_H617A_4A61.");
        }
        catch (Exception ex)
        {
            Log("Automatic BLE discovery could not start: " + ex.Message);
        }
    }

    private void AutoConnectWatcher_Received(BluetoothLEAdvertisementWatcher sender, BluetoothLEAdvertisementReceivedEventArgs e)
    {
        if (e.BluetoothAddress != H617ABluetoothAddress) return;

        var name = string.IsNullOrWhiteSpace(e.Advertisement.LocalName)
            ? "Govee_H617A_4A61"
            : e.Advertisement.LocalName;

        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (writeCharacteristic != null || userRequestedDisconnect || scanActive) return;
            if ((DateTime.Now - lastAutoConnectAttempt).TotalSeconds < 5) return;

            lastAutoConnectAttempt = DateTime.Now;
            var item = devices.FirstOrDefault(d => d.Address == e.BluetoothAddress);
            if (item == null)
            {
                item = new DeviceItem(e.BluetoothAddress, name, e.RawSignalStrengthInDBm);
                devices.Add(item);
            }

            selectedAddress = e.BluetoothAddress;
            userRequestedDisconnect = false;
            watcher?.Stop();
            Log($"Known H617A detected ({e.RawSignalStrengthInDBm} dBm). Connecting automatically...");
            _ = AutoConnectToDevice(item);
        }));
    }

    private async Task AutoConnectToDevice(DeviceItem item)
    {
        if (Interlocked.Exchange(ref autoConnectInProgress, 1) != 0) return;

        try
        {
            var connected = await ConnectToAddress(item.Address, item.Name, item.Rssi, false);
            if (!connected && !userRequestedDisconnect)
            {
                SetStatus("H617A not ready — retrying discovery...");
                Log("Automatic connection failed. Discovery will retry in 5 seconds.");
                await Task.Delay(5000);
                StartAutoConnectDiscovery();
            }
        }
        finally
        {
            Interlocked.Exchange(ref autoConnectInProgress, 0);
        }
    }

    private void Scan_Click(object sender, RoutedEventArgs e)
    {
        userRequestedDisconnect = false;
        devices.Clear();
        watcher?.Stop();
        watcher = new BluetoothLEAdvertisementWatcher { ScanningMode = BluetoothLEScanningMode.Active };
        watcher.Received += Watcher_Received;
        watcher.Start();
        scanActive = true;
        ScanButton.IsEnabled = false;
        Log("Scanning for BLE devices...");
        _ = Task.Delay(8000).ContinueWith(_ => Dispatcher.Invoke(() =>
        {
            if (scanActive)
            {
                watcher?.Stop();
                scanActive = false;
                ScanButton.IsEnabled = true;
                Log($"Scan finished. {devices.Count} device(s) found.");
                if (writeCharacteristic == null) StartAutoConnectDiscovery();
            }
        }));
    }

    private void Watcher_Received(BluetoothLEAdvertisementWatcher sender, BluetoothLEAdvertisementReceivedEventArgs e)
    {
        var name = e.Advertisement.LocalName;
        if (string.IsNullOrWhiteSpace(name) || !name.Contains("Govee_H617A", StringComparison.OrdinalIgnoreCase)) return;
        Dispatcher.Invoke(() =>
        {
            var id = e.BluetoothAddress;
            if (devices.Any(d => d.Address == id)) return;
            devices.Add(new DeviceItem(id, name, e.RawSignalStrengthInDBm));
            Log($"Found {name}  RSSI {e.RawSignalStrengthInDBm} dBm");
            ConnectButton.IsEnabled = true;
        });
    }

    private async void Connect_Click(object sender, RoutedEventArgs e)
    {
        if (DeviceCombo.SelectedItem is not DeviceItem item)
        {
            if (devices.Count > 0) DeviceCombo.SelectedIndex = 0;
            else { Log("Scan first and select a strip."); return; }
            item = (DeviceItem)DeviceCombo.SelectedItem;
        }
        selectedAddress = item.Address;
        userRequestedDisconnect = false;
        watcher?.Stop();
        ConnectButton.IsEnabled = false;
        await ConnectToAddress(item.Address, item.Name, item.Rssi, false);
    }

    private async Task<bool> ConnectToAddress(ulong address, string name, int rssi, bool recovering)
    {
        await reconnectGate.WaitAsync();
        try
        {
            if (!recovering) SetStatus("Connecting...");
            CleanupConnectionObjects();
            Log($"Opening BLE address {address:X} ({(recovering ? "recovery" : "manual connect")}).");
            var device = await BluetoothLEDevice.FromBluetoothAddressAsync(address);
            if (device == null) throw new Exception("Windows could not open the BLE device.");
            bleDevice = device;
            bleDevice.ConnectionStatusChanged += BleDevice_ConnectionStatusChanged;

            // Ask Windows to maintain the BLE link while this controller is connected.
            // This is a Windows GATT session setting, not an undocumented controller command.
            gattSession = await GattSession.FromDeviceIdAsync(bleDevice.BluetoothDeviceId);
            if (gattSession != null)
            {
                gattSession.MaintainConnection = true;
                Log("Windows GATT MaintainConnection enabled.");
            }
            connectionStarted = DateTime.Now;
            lastCommandLabel = "(none)";
            lastCommandTime = DateTime.MinValue;

            // Fresh uncached GATT discovery is intentional after each connect/recovery.
            var servicesResult = await bleDevice.GetGattServicesAsync(BluetoothCacheMode.Uncached);
            if (servicesResult.Status != GattCommunicationStatus.Success) throw new Exception($"Service discovery failed: {servicesResult.Status}");
            var service = servicesResult.Services.FirstOrDefault(s => s.Uuid.ToString().Equals(ServiceUuid, StringComparison.OrdinalIgnoreCase));
            if (service == null) throw new Exception("Govee control service not found.");
            var charsResult = await service.GetCharacteristicsAsync(BluetoothCacheMode.Uncached);
            if (charsResult.Status != GattCommunicationStatus.Success) throw new Exception($"Characteristic discovery failed: {charsResult.Status}");
            writeCharacteristic = charsResult.Characteristics.FirstOrDefault(c => c.Uuid.ToString().Equals(WriteUuid, StringComparison.OrdinalIgnoreCase));
            if (writeCharacteristic == null) throw new Exception("Control characteristic not found.");

            StartHeartbeat();
            SetStatus(recovering ? "Reconnected" : "Connected");
            DeviceInfo.Text = $"{name}\nAddress: {address:X}\nRSSI: {rssi} dBm";
            DisconnectButton.IsEnabled = true;
            ConnectButton.IsEnabled = false;
            Log(recovering ? "BLE connection recovered. GATT refreshed." : "Connected. Control characteristic ready.");
            return true;
        }
        catch (Exception ex)
        {
            SetStatus(recovering ? "Reconnect failed" : "Connection failed");
            Log((recovering ? "Reconnect error: " : "ERROR: ") + ex.Message);
            CleanupConnectionObjects();
            ConnectButton.IsEnabled = true;
            DisconnectButton.IsEnabled = false;
            return false;
        }
        finally { reconnectGate.Release(); }
    }

    private void BleDevice_ConnectionStatusChanged(BluetoothLEDevice sender, object args)
    {
        Dispatcher.Invoke(() =>
        {
            if (sender.ConnectionStatus == BluetoothConnectionStatus.Disconnected && !userRequestedDisconnect && selectedAddress.HasValue)
            {
                var connectedFor = connectionStarted == DateTime.MinValue ? "unknown" : (DateTime.Now - connectionStarted).ToString(@"mm\:ss");
                var lastCmd = lastCommandTime == DateTime.MinValue ? "none" : $"{lastCommandLabel} at {lastCommandTime:HH:mm:ss} ({(DateTime.Now-lastCommandTime).TotalSeconds:F1}s ago)";
                SetStatus("Connection lost — recovering...");
                Log($"BLE link dropped after {connectedFor}. Last command: {lastCmd}. Windows status: Disconnected. Automatic recovery starting.");
                _ = RecoverConnection();
            }
        });
    }

    private async Task RecoverConnection()
    {
        if (Interlocked.Exchange(ref recoveryInProgress, 1) != 0) return;
        try
        {
            if (!selectedAddress.HasValue || userRequestedDisconnect) return;
            await Task.Delay(900);
            if (!selectedAddress.HasValue || userRequestedDisconnect) return;
            var address = selectedAddress.Value;
            var item = devices.FirstOrDefault(d => d.Address == address);
            var name = item?.Name ?? "Govee_H617A";
            var rssi = item?.Rssi ?? 0;
            for (int attempt = 1; attempt <= 3; attempt++)
            {
                if (userRequestedDisconnect) return;
                Log($"Reconnect attempt {attempt}/3...");
                if (await ConnectToAddress(address, name, rssi, true)) return;
                await Task.Delay(1500 * attempt);
            }
            SetStatus("Disconnected — searching for H617A...");
            Log("Automatic recovery exhausted. Returning to BLE discovery and retrying automatically.");
            if (!userRequestedDisconnect) StartAutoConnectDiscovery();
        }
        finally { Interlocked.Exchange(ref recoveryInProgress, 0); }
    }

    private void Disconnect_Click(object sender, RoutedEventArgs e)
    {
        if (connectionStarted != DateTime.MinValue)
            Log($"Manual disconnect requested. Session duration {(DateTime.Now - connectionStarted).ToString(@"mm\:ss")}.");
        userRequestedDisconnect = true;
        watcher?.Stop();
        selectedAddress = null;
        brightnessDebounce?.Cancel();
        CleanupConnectionObjects();
        SetStatus("Disconnected");
        Log("Disconnected by user. Auto-reconnect disabled.");
    }

    private async void ApplyColor_Click(object sender, RoutedEventArgs e)
    {
        if (!TryParseHex(HexBox.Text, out var rgb)) { Log("Invalid HEX color. Use #RRGGBB."); return; }
        await SendColor(rgb.r, rgb.g, rgb.b);
    }

    private async void Preset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is WpfButton b && b.Tag is string hex && TryParseHex(hex, out var rgb))
        {
            HexBox.Text = hex;
            await SendColor(rgb.r, rgb.g, rgb.b);
        }
    }

    private async void ApplyScene_Click(object sender, RoutedEventArgs e)
    {
        if (SceneCombo.SelectedItem is not string scene) return;
        ushort code = scene switch
        {
            "Sunrise" => 0x0000,
            "Sunset" => 0x0001,
            "Rainbow" => 0x0016,
            _ => 0x0000
        };
        await SendPacket(0x05, new byte[] { 0x04, (byte)(code & 0xFF), (byte)(code >> 8) }, $"Scene {scene} (0x{code:X4})");
    }

    private async void PowerOn_Click(object sender, RoutedEventArgs e) => await SendPacket(0x01, new byte[] { 0x01 }, "Power on");
    private async void PowerOff_Click(object sender, RoutedEventArgs e) => await SendPacket(0x01, new byte[] { 0x00 }, "Power off");

    private void Brightness_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (BrightnessLabel == null || BrightnessSlider == null) return;
        BrightnessLabel.Text = $"{(int)e.NewValue}%";
        if (suppressBrightness || !IsLoaded || writeCharacteristic == null) return;
        brightnessDebounce?.Cancel();
        brightnessDebounce?.Dispose();
        brightnessDebounce = new CancellationTokenSource();
        var token = brightnessDebounce.Token;
        int percent = Math.Clamp((int)Math.Round(e.NewValue), 1, 100);
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(250, token);
                byte rawBrightness = (byte)Math.Round(0x14 + (percent - 1) * (0xFE - 0x14) / 99.0);
                await SendPacket(0x04, new byte[] { rawBrightness }, $"Brightness {percent}% (0x{rawBrightness:X2})");
            }
            catch (OperationCanceledException) { }
        });
    }

    // H617A heartbeat captured from the Govee app: AA 01 + 17 zero bytes + AB.
    // The controller reportedly drops an idle BLE client after about 10 seconds;
    // the app refreshes the link with this packet every ~2 seconds.
    private void StartHeartbeat()
    {
        StopHeartbeat();
        heartbeatFailures = 0;
        heartbeatTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        heartbeatTimer.Tick += HeartbeatTimer_Tick;
        heartbeatTimer.Start();
        Log("Govee BLE heartbeat enabled (2-second interval).");
    }

    private void StopHeartbeat()
    {
        if (heartbeatTimer == null) return;
        heartbeatTimer.Stop();
        heartbeatTimer.Tick -= HeartbeatTimer_Tick;
        heartbeatTimer = null;
    }

    private async void HeartbeatTimer_Tick(object? sender, EventArgs e)
    {
        await writeGate.WaitAsync();
        try
        {
            var characteristic = writeCharacteristic;
            if (characteristic == null || bleDevice?.ConnectionStatus != BluetoothConnectionStatus.Connected) return;
            var packet = new byte[20];
            packet[0] = 0xAA;
            packet[1] = 0x01;
            packet[19] = 0xAB; // XOR checksum: AA ^ 01
            var writer = new DataWriter();
            writer.WriteBytes(packet);
            var result = await characteristic.WriteValueWithResultAsync(writer.DetachBuffer(), GattWriteOption.WriteWithResponse);
            if (result.Status == GattCommunicationStatus.Success)
            {
                heartbeatFailures = 0;
            }
            else
            {
                heartbeatFailures++;
                if (heartbeatFailures == 1 || heartbeatFailures % 3 == 0)
                    Log($"Heartbeat write status: {result.Status} (consecutive failures: {heartbeatFailures}).");
            }
        }
        catch (Exception ex)
        {
            heartbeatFailures++;
            if (heartbeatFailures == 1 || heartbeatFailures % 3 == 0)
                Log($"Heartbeat error (consecutive failures: {heartbeatFailures}): {ex.Message}");
        }
        finally { writeGate.Release(); }
    }

    private async Task SendColor(byte r, byte g, byte b)
    {
        // H617A RGBIC whole-strip colour mode (0x15) and mask.
        var payload = new byte[] { 0x15, 0x01, r, g, b, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x7F };
        await SendPacket(0x05, payload, $"Color #{r:X2}{g:X2}{b:X2}");
    }

    private async Task SendPacket(byte command, byte[] payload, string label, int postWriteDelayMs = 120)
    {
        await writeGate.WaitAsync();
        try
        {
            if (writeCharacteristic == null) { Log("Not connected. Connect first."); return; }
            var packet = BuildPacket(command, payload);
            for (int attempt = 1; attempt <= 2; attempt++)
            {
                try
                {
                    var characteristic = writeCharacteristic;
                    if (characteristic == null) throw new Exception("BLE characteristic unavailable.");
                    var writer = new DataWriter();
                    writer.WriteBytes(packet);
                    var result = await characteristic.WriteValueWithResultAsync(writer.DetachBuffer(), GattWriteOption.WriteWithResponse);
                    if (result.Status == GattCommunicationStatus.Success)
                    {
                        lastCommandLabel = label;
                        lastCommandTime = DateTime.Now;
                        Log(label + " sent.");
                        await Task.Delay(postWriteDelayMs); // paced BLE writes; shorter for segment frames
                        return;
                    }
                    Log($"BLE write returned {result.Status} (attempt {attempt}/2).");
                }
                catch (Exception ex) { Log($"BLE write error (attempt {attempt}/2): {ex.Message}"); }

                if (attempt == 1 && selectedAddress.HasValue && !userRequestedDisconnect)
                {
                    Log("Refreshing BLE connection before retry...");
                    var item = devices.FirstOrDefault(d => d.Address == selectedAddress.Value);
                    await ConnectToAddress(selectedAddress.Value, item?.Name ?? "Govee_H617A", item?.Rssi ?? 0, true);
                    await Task.Delay(300);
                }
            }
            Log(label + " failed after retry.");
        }
        finally { writeGate.Release(); }
    }

    private static byte[] BuildPacket(byte command, byte[] payload)
    {
        var packet = new byte[20];
        packet[0] = 0x33; packet[1] = command;
        Array.Copy(payload, 0, packet, 2, Math.Min(payload.Length, 17));
        byte checksum = 0;
        for (int i = 0; i < 19; i++) checksum ^= packet[i];
        packet[19] = checksum;
        return packet;
    }

    private static bool TryParseHex(string input, out (byte r, byte g, byte b) rgb)
    {
        rgb = default;
        var s = input.Trim().TrimStart('#');
        if (s.Length != 6) return false;
        try { rgb = (Convert.ToByte(s[..2], 16), Convert.ToByte(s[2..4], 16), Convert.ToByte(s[4..6], 16)); return true; }
        catch { return false; }
    }

    private void CleanupConnectionObjects()
    {
        StopHeartbeat();
        if (gattSession != null)
        {
            try { gattSession.MaintainConnection = false; } catch { }
            gattSession.Dispose();
            gattSession = null;
        }
        if (bleDevice != null)
        {
            bleDevice.ConnectionStatusChanged -= BleDevice_ConnectionStatusChanged;
            bleDevice.Dispose();
        }
        writeCharacteristic = null;
        bleDevice = null;
        ConnectButton.IsEnabled = true;
        DisconnectButton.IsEnabled = false;
        DeviceInfo.Text = "";
    }

    private void SetStatus(string value) => ConnectionStatus.Text = value;
    private void Log(string value)
    {
        LogBox.AppendText($"[{DateTime.Now:HH:mm:ss}] {value}\n");
        LogBox.ScrollToEnd();
    }
}

public sealed class DeviceItem
{
    public ulong Address { get; }
    public string Name { get; }
    public int Rssi { get; }
    public string DisplayName => $"{Name}  ({Rssi} dBm)";
    public DeviceItem(ulong address, string name, int rssi) { Address = address; Name = name; Rssi = rssi; }
}