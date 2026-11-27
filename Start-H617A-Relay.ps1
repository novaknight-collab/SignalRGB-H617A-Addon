# H617A UDP-to-TCP loopback relay
# Receives SignalRGB JSON datagrams on 127.0.0.1:18766 and forwards each
# as newline-delimited JSON to the TCP bridge built into H617AController.exe
# at 127.0.0.1:18765.
#
# First launch H617AController.exe and connect it to the Govee H617A.
# Then run this relay in a separate PowerShell window.
# Press Ctrl+C to stop.

$ErrorActionPreference = "Stop"

$UdpListenAddress = [System.Net.IPAddress]::Loopback
$UdpListenPort = 18766
$TcpTargetAddress = "127.0.0.1"
$TcpTargetPort = 18765

$udp = $null
$tcpClient = $null
$tcpStream = $null

function Close-TcpBridge {
    if ($script:tcpStream) {
        try { $script:tcpStream.Dispose() } catch {}
        $script:tcpStream = $null
    }
    if ($script:tcpClient) {
        try { $script:tcpClient.Dispose() } catch {}
        $script:tcpClient = $null
    }
}

function Connect-TcpBridge {
    Close-TcpBridge
    $script:tcpClient = [System.Net.Sockets.TcpClient]::new()
    $script:tcpClient.NoDelay = $true
    $script:tcpClient.Connect($TcpTargetAddress, $TcpTargetPort)
    $script:tcpStream = $script:tcpClient.GetStream()
}

try {
    $localEndpoint = [System.Net.IPEndPoint]::new($UdpListenAddress, $UdpListenPort)
    $udp = [System.Net.Sockets.UdpClient]::new($localEndpoint)

    Write-Host "H617A relay listening on 127.0.0.1:18766"
    Write-Host ("Forwarding to H617AController TCP bridge at " + $TcpTargetAddress + ":" + $TcpTargetPort)
    Write-Host "Make sure H617AController.exe is running and connected to the strip. Press Ctrl+C to stop."

    $remoteEndpoint = [System.Net.IPEndPoint]::new([System.Net.IPAddress]::Any, 0)

    while ($true) {
        $datagram = $udp.Receive([ref]$remoteEndpoint)
        $json = [System.Text.Encoding]::UTF8.GetString($datagram).Trim()

        try {
            $rgb = $json | ConvertFrom-Json -ErrorAction Stop
            if ($rgb.type -ne "rgb") { continue }

            $packet = @{
                type = "rgb"
                r = [Math]::Max(0, [Math]::Min(255, [int]$rgb.r))
                g = [Math]::Max(0, [Math]::Min(255, [int]$rgb.g))
                b = [Math]::Max(0, [Math]::Min(255, [int]$rgb.b))
            }
            $line = (ConvertTo-Json -InputObject $packet -Compress) + [Environment]::NewLine
            $bytes = [System.Text.Encoding]::UTF8.GetBytes($line)

            if ($null -eq $tcpClient -or $null -eq $tcpStream -or -not $tcpClient.Connected) {
                Connect-TcpBridge
            }

            $tcpStream.Write($bytes, 0, $bytes.Length)
        }
        catch {
            Write-Warning ("Relay send/parse error: " + $_.Exception.Message)
            Close-TcpBridge
        }
    }
}
finally {
    if ($udp) { try { $udp.Dispose() } catch {} }
    Close-TcpBridge
    Write-Host "H617A relay stopped."
}
