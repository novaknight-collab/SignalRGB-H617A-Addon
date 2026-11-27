Item {
    anchors.fill: parent

    Column {
        anchors.left: parent.left
        anchors.right: parent.right
        anchors.top: parent.top
        spacing: 8

        Label {
            text: "Govee H617A Local Bridge"
            font.pixelSize: 18
            font.bold: true
            color: theme.primarytextcolor
        }

        Label {
            width: parent.width
            wrapMode: Text.WordWrap
            color: theme.secondarytextcolor
            text: "SignalRGB sends color data to a local UDP relay. The relay forwards it to the TCP bridge built into H617AController.exe, which controls the strip over Bluetooth LE."
        }

        Label {
            text: "SignalRGB to UDP 127.0.0.1:18766"
            color: theme.primarytextcolor
            font.family: "monospace"
        }

        Label {
            text: "Relay to TCP 127.0.0.1:18765"
            color: theme.primarytextcolor
            font.family: "monospace"
        }

        Label {
            width: parent.width
            wrapMode: Text.WordWrap
            color: theme.secondarytextcolor
            text: "Start H617AController.exe and connect to the strip first. Then start Start-H617A-Relay.ps1 before using this device in SignalRGB."
        }
    }
}
