/*
 * SignalRGB H617A addon.
 * SignalRGB sends RGB JSON over UDP to a local relay. The relay forwards it
 * as newline-delimited JSON to H617AController over TCP.
 */
/* global device:readonly, service:readonly, udp:readonly */

export function Name() { return "Govee H617A"; }
export function Version() { return "0.1.0"; }
export function VendorId() { return 0x0000; }
export function ProductId() { return 0x0000; }
export function Type() { return "network"; }
export function Publisher() { return "novaknight-collab"; }
export function Size() { return [1, 1]; }
export function DefaultPosition() { return [50, 50]; }
export function DefaultScale() { return 10.0; }
export function DefaultComponentBrand() { return "Govee"; }
export function SubdeviceController() { return false; }

const RELAY_HOST = "127.0.0.1";
const RELAY_UDP_PORT = 18766;
const FRAME_INTERVAL_MS = 33;
const HEARTBEAT_INTERVAL_MS = 1000;

let lastColor = "";
let lastSendAt = 0;

export function ControllableParameters() {
    return [];
}

export function Initialize() {
    // Use the supported UDP feature rather than the unavailable TCP module.
    device.addFeature("udp");
    device.setName("Govee H617A (Local Bridge)");
    device.setSize(1, 1);
    device.setControllableLeds(["H617A"], [[0, 0]]);
    device.log("[H617A] Initialized; UDP relay target 127.0.0.1:18766");
}

export function Render() {
    const now = Date.now();
    if (now - lastSendAt < FRAME_INTERVAL_MS) return;

    const rgb = device.color(0, 0);
    const r = Math.max(0, Math.min(255, Math.round(rgb[0])));
    const g = Math.max(0, Math.min(255, Math.round(rgb[1])));
    const b = Math.max(0, Math.min(255, Math.round(rgb[2])));
    const colorKey = r + "," + g + "," + b;

    if (colorKey === lastColor && now - lastSendAt < HEARTBEAT_INTERVAL_MS) return;

    lastColor = colorKey;
    lastSendAt = now;
    udp.send(RELAY_HOST, RELAY_UDP_PORT, { type: "rgb", r: r, g: g, b: b });
}

export function Shutdown() {
    lastColor = "";
    lastSendAt = 0;
}

/*
 * Register one fixed local controller on the first discovery update.
 * This follows the deferred registration pattern used by community
 * SignalRGB network bridge addons.
 */
export function DiscoveryService() {
    this.announced = false;

    this.Initialize = function () {
        service.log("[H617A] Discovery service initialized");
    };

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
            firmwareVersion: "Local UDP/TCP relay"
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
