/*
 * SignalRGB H617A addon.
 * Sends per-segment RGB values to the local BLE controller over UDP.
 */
/* global device:readonly, service:readonly, udp:readonly */

export function Name() { return "Govee H617A"; }
export function Version() { return "0.2.0"; }
export function VendorId() { return 0x0000; }
export function ProductId() { return 0x0000; }
export function Type() { return "network"; }
export function Publisher() { return "novaknight-collab"; }
export function Size() { return [15, 1]; }
export function DefaultPosition() { return [50, 50]; }
export function DefaultScale() { return 10.0; }
export function DefaultComponentBrand() { return "Govee"; }
export function SubdeviceController() { return false; }

const RELAY_HOST = "127.0.0.1";
const RELAY_UDP_PORT = 18766;
const FRAME_INTERVAL_MS = 50;
const HEARTBEAT_INTERVAL_MS = 1000;

let lastColors = "";
let lastSendAt = 0;

export function ControllableParameters() { return []; }

export function Initialize() {
    device.addFeature("udp");
    device.setName("Govee H617A (Local Bridge)");
    device.setSize(15, 1);
    const names = [];
    const positions = [];
    for (let i = 0; i < 15; i++) {
        names.push("H617A Segment " + (i + 1));
        positions.push([i, 0]);
    }
    device.setControllableLeds(names, positions);
    device.log("[H617A] Initialized with 15 independently mapped segments; UDP target 127.0.0.1:18766");
}

export function Render() {
    const now = Date.now();
    if (now - lastSendAt < FRAME_INTERVAL_MS) return;

    const colors = [];
    for (let i = 0; i < 15; i++) {
        const rgb = device.color(i, 0);
        colors.push([
            Math.max(0, Math.min(255, Math.round(rgb[0]))),
            Math.max(0, Math.min(255, Math.round(rgb[1]))),
            Math.max(0, Math.min(255, Math.round(rgb[2])))
        ]);
    }
    const colorKey = JSON.stringify(colors);
    if (colorKey === lastColors && now - lastSendAt < HEARTBEAT_INTERVAL_MS) return;

    lastColors = colorKey;
    lastSendAt = now;
    udp.send(RELAY_HOST, RELAY_UDP_PORT, { type: "rgb-segments", colors: colors });
}

export function Shutdown() {
    lastColors = "";
    lastSendAt = 0;
}

export function DiscoveryService() {
    this.announced = false;
    this.Initialize = function () { service.log("[H617A] Discovery service initialized"); };
    this.Update = function () {
        if (this.announced) return;
        this.announced = true;
        const value = {
            id: "signalrgb-govee-h617a-local",
            name: "Govee H617A (Local Bridge)",
            ip: RELAY_HOST,
            hostname: "localhost",
            port: RELAY_UDP_PORT,
            model: "H617A",
            firmwareVersion: "Local UDP/BLE segment bridge"
        };
        const virtualController = new H617AController(value);
        service.addController(virtualController);
        virtualController.announce();
        service.log("[H617A] Virtual controller announced");
    };
    this.CheckForDevices = function () {};
    this.Shutdown = function () {};
    this.Discovered = function (_) {};
    this.Removal = function (_) {};
}

class H617AController {
    constructor(value) {
        this.id = value.id;
        this.name = value.name;
        this.ip = value.ip;
        this.hostname = value.hostname;
        this.port = value.port;
        this.model = value.model;
        this.firmwareVersion = value.firmwareVersion;
        this.connected = true;
        this.announced = false;
    }
    announce() {
        if (this.announced) return;
        service.saveSetting(this.id, "name", this.name);
        service.saveSetting(this.id, "ip", this.ip);
        service.updateController(this);
        service.announceController(this);
        this.announced = true;
        service.updateController(this);
    }
    update() {}
}
