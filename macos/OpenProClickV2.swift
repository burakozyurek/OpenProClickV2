import Foundation
import Cocoa
import IOKit
import IOKit.hid

// MARK: - Razer 90-Byte HID Protocol (IOKit Feature Reports)

final class RazerDeviceStatus {
    var deviceName: String = "Razer Pro Click V2"
    var connectionMode: String = "2.4GHz Wireless"
    var productId: Int = 0x00D1
    var batteryRaw: Int = 0
    var batteryPercent: Int = 0
    var isCharging: Bool = false
    var pollingRateHz: Int = 250
    var dpiX: Int = 1600
    var idleTimeSeconds: Int = 60
    var lowBatteryThresholdPercent: Int = 15
    var firmwareVersion: String = "v1.00"
    var isAwake: Bool = false
}

final class RazerMacHid {
    static let vendorId: Int = 0x1532
    static let txId: UInt8 = 0x1F
    static let supportedPids: [Int: (String, String)] = [
        0x00D0: ("Razer Pro Click V2", "Wired USB-C"),
        0x00D1: ("Razer Pro Click V2", "2.4GHz Wireless"),
        0x00C7: ("Razer Pro Click V2 Vertical", "Wired USB-C"),
        0x00C8: ("Razer Pro Click V2 Vertical", "2.4GHz Wireless")
    ]

    private static let lock = NSLock()

    static func openControlDevice() -> (IOHIDDevice, Int)? {
        let manager = IOHIDManagerCreate(kCFAllocatorDefault, IOOptionBits(kIOHIDOptionsTypeNone))
        let match: [String: Any] = [
            kIOHIDVendorIDKey as String: vendorId
        ]
        IOHIDManagerSetDeviceMatching(manager, match as CFDictionary)
        IOHIDManagerOpen(manager, IOOptionBits(kIOHIDOptionsTypeNone))

        guard let deviceSet = IOHIDManagerCopyDevices(manager) as? Set<IOHIDDevice> else {
            IOHIDManagerClose(manager, IOOptionBits(kIOHIDOptionsTypeNone))
            return nil
        }

        // Prefer Wired USB-C (0x00D0 / 0x00C7) over Wireless dongle if both are connected
        var wirelessFallback: (IOHIDDevice, Int)? = nil
        for dev in deviceSet {
            let pid = (IOHIDDeviceGetProperty(dev, kIOHIDProductIDKey as CFString) as? NSNumber)?.intValue ?? 0
            guard supportedPids[pid] != nil else { continue }
            let maxFeature = (IOHIDDeviceGetProperty(dev, kIOHIDMaxFeatureReportSizeKey as CFString) as? NSNumber)?.intValue ?? 0
            guard maxFeature >= 90 else { continue }

            if IOHIDDeviceOpen(dev, IOOptionBits(kIOHIDOptionsTypeNone)) == kIOReturnSuccess {
                if pid == 0x00D0 || pid == 0x00C7 {
                    return (dev, pid)
                }
                if wirelessFallback == nil {
                    wirelessFallback = (dev, pid)
                } else {
                    IOHIDDeviceClose(dev, IOOptionBits(kIOHIDOptionsTypeNone))
                }
            }
        }
        return wirelessFallback
    }

    private static func buildReport(cmdClass: UInt8, cmdId: UInt8, dataSize: UInt8, args: [UInt8] = []) -> [UInt8] {
        var buf = [UInt8](repeating: 0, count: 90)
        buf[0] = 0x00 // Status: New Command
        buf[1] = txId
        buf[5] = dataSize
        buf[6] = cmdClass
        buf[7] = cmdId
        for i in 0..<min(args.count, 80) {
            buf[8 + i] = args[i]
        }
        var crc: UInt8 = 0
        for i in 2..<88 {
            crc ^= buf[i]
        }
        buf[88] = crc
        return buf
    }

    private static func transact(device: IOHIDDevice, cmdClass: UInt8, cmdId: UInt8, dataSize: UInt8, args: [UInt8] = [], maxRetries: Int = 4) -> [UInt8]? {
        var req = buildReport(cmdClass: cmdClass, cmdId: cmdId, dataSize: dataSize, args: args)
        var resp = [UInt8](repeating: 0, count: 90)

        for _ in 0..<maxRetries {
            let setRes = req.withUnsafeMutableBufferPointer { ptr -> IOReturn in
                IOHIDDeviceSetReport(device, kIOHIDReportTypeFeature, 0, ptr.baseAddress!, 90)
            }
            if setRes != kIOReturnSuccess {
                usleep(45_000)
                continue
            }

            usleep(80_000)

            var respLen = resp.count
            let getRes = resp.withUnsafeMutableBufferPointer { ptr -> IOReturn in
                IOHIDDeviceGetReport(device, kIOHIDReportTypeFeature, 0, ptr.baseAddress!, &respLen)
            }
            if getRes != kIOReturnSuccess || respLen < 90 {
                usleep(45_000)
                continue
            }

            let status = resp[0]
            if resp[1] == txId && resp[6] == cmdClass && resp[7] == cmdId {
                if status == 0x02 {
                    var calcCrc: UInt8 = 0
                    for i in 2..<88 { calcCrc ^= resp[i] }
                    if resp[88] == calcCrc {
                        return resp
                    }
                } else if status == 0x04 {
                    return nil // Mouse wireless link asleep
                }
            }
            usleep(50_000)
        }
        return nil
    }

    static func decodePollingRate(_ code: UInt8) -> Int {
        switch code {
        case 0x01: return 1000
        case 0x02: return 500
        case 0x04: return 250
        case 0x08: return 125
        default: return 0
        }
    }

    static func encodePollingRate(_ hz: Int) -> UInt8 {
        switch hz {
        case 1000: return 0x01
        case 500:  return 0x02
        case 250:  return 0x04
        case 125:  return 0x08
        default:   return 0x04
        }
    }

    static func setPollingRate(_ hz: Int) -> Bool {
        lock.lock()
        defer { lock.unlock() }
        guard let (dev, _) = openControlDevice() else { return false }
        defer { IOHIDDeviceClose(dev, IOOptionBits(kIOHIDOptionsTypeNone)) }
        let code = encodePollingRate(hz)
        return transact(device: dev, cmdClass: 0x00, cmdId: 0x05, dataSize: 0x01, args: [code]) != nil
    }

    static func setDpi(_ dpi: Int) -> Bool {
        lock.lock()
        defer { lock.unlock() }
        guard let (dev, _) = openControlDevice() else { return false }
        defer { IOHIDDeviceClose(dev, IOOptionBits(kIOHIDOptionsTypeNone)) }
        let clamped = max(100, min(30000, dpi))
        let hi = UInt8((clamped >> 8) & 0xFF)
        let lo = UInt8(clamped & 0xFF)
        return transact(device: dev, cmdClass: 0x04, cmdId: 0x05, dataSize: 0x07, args: [0x01, hi, lo, hi, lo, 0x00, 0x00]) != nil
    }

    static func setIdleTime(seconds: Int) -> Bool {
        lock.lock()
        defer { lock.unlock() }
        guard let (dev, _) = openControlDevice() else { return false }
        defer { IOHIDDeviceClose(dev, IOOptionBits(kIOHIDOptionsTypeNone)) }
        let s = max(60, min(900, seconds))
        return transact(device: dev, cmdClass: 0x07, cmdId: 0x03, dataSize: 0x02, args: [UInt8((s >> 8) & 0xFF), UInt8(s & 0xFF)]) != nil
    }

    static func setChroma(mode: Int, r: UInt8, g: UInt8, b: UInt8, brightness: UInt8 = 255) -> Bool {
        lock.lock()
        defer { lock.unlock() }
        guard let (dev, _) = openControlDevice() else { return false }
        defer { IOHIDDeviceClose(dev, IOOptionBits(kIOHIDOptionsTypeNone)) }

        _ = transact(device: dev, cmdClass: 0x0F, cmdId: 0x04, dataSize: 0x03, args: [0x01, 0x00, brightness])
        if mode == 0 {
            return transact(device: dev, cmdClass: 0x0F, cmdId: 0x02, dataSize: 0x06, args: [0x01, 0x00, 0x00, 0, 0, 0]) != nil
        } else if mode == 1 {
            return transact(device: dev, cmdClass: 0x0F, cmdId: 0x02, dataSize: 0x06, args: [0x01, 0x00, 0x03, 0, 0, 0]) != nil
        } else {
            return transact(device: dev, cmdClass: 0x0F, cmdId: 0x02, dataSize: 0x09, args: [0x01, 0x00, 0x01, 0x00, 0x00, 0x01, r, g, b]) != nil
        }
    }

    static func setButtonPairMode(isThumb: Bool, mode: Int, reversed: Bool) -> Bool {
        lock.lock()
        defer { lock.unlock() }
        guard let (dev, _) = openControlDevice() else { return false }
        defer { IOHIDDeviceClose(dev, IOOptionBits(kIOHIDOptionsTypeNone)) }

        let btnA: UInt8 = isThumb ? 0x04 : 0x34
        let btnB: UInt8 = isThumb ? 0x05 : 0x35

        var actA: [UInt8]
        var actB: [UInt8]
        switch mode {
        case 1:
            actA = [0x0E, 0x03, 0x68, 0x00, 0x14]
            actB = [0x0E, 0x03, 0x69, 0x00, 0x14]
        case 2:
            actA = [0x01, 0x01, 0x0A, 0x00, 0x00]
            actB = [0x01, 0x01, 0x09, 0x00, 0x00]
        case 3:
            actA = [0x01, 0x01, 0x04, 0x00, 0x00]
            actB = [0x01, 0x01, 0x05, 0x00, 0x00]
        case 4:
            actA = [0x02, 0x02, 0x00, 0x4B, 0x00]
            actB = [0x02, 0x02, 0x00, 0x4E, 0x00]
        default:
            actA = [0x02, 0x02, 0x00, 0x4A, 0x00]
            actB = [0x02, 0x02, 0x00, 0x4D, 0x00]
        }

        if reversed { swap(&actA, &actB) }

        var ok = true
        for prof: UInt8 in [0x01, 0x00] {
            for layer: UInt8 in [0x00, 0x01] {
                let r1 = transact(device: dev, cmdClass: 0x02, cmdId: 0x0C, dataSize: 0x0A, args: [prof, btnA, layer] + actA + [0, 0])
                let r2 = transact(device: dev, cmdClass: 0x02, cmdId: 0x0C, dataSize: 0x0A, args: [prof, btnB, layer] + actB + [0, 0])
                if prof == 0x01 && layer == 0x00 {
                    ok = (r1 != nil && r2 != nil)
                }
            }
        }
        return ok
    }

    static func getStatus() -> RazerDeviceStatus? {
        lock.lock()
        defer { lock.unlock() }
        guard let (dev, pid) = openControlDevice() else { return nil }
        defer { IOHIDDeviceClose(dev, IOOptionBits(kIOHIDOptionsTypeNone)) }

        let st = RazerDeviceStatus()
        if let info = supportedPids[pid] {
            st.deviceName = info.0
            st.connectionMode = info.1
        }
        st.productId = pid

        if let bat = transact(device: dev, cmdClass: 0x07, cmdId: 0x80, dataSize: 0x02) {
            st.batteryRaw = Int(bat[9])
            st.batteryPercent = Int((Double(st.batteryRaw) / 255.0 * 100.0).rounded())
            st.isAwake = st.batteryRaw > 0 || pid == 0x00D0 || pid == 0x00C7
        }
        if !st.isAwake { return st }

        if let chg = transact(device: dev, cmdClass: 0x07, cmdId: 0x84, dataSize: 0x02) {
            st.isCharging = chg[9] != 0
        }
        if let poll = transact(device: dev, cmdClass: 0x00, cmdId: 0x85, dataSize: 0x01) {
            st.pollingRateHz = decodePollingRate(poll[8])
        }
        if let dpi = transact(device: dev, cmdClass: 0x04, cmdId: 0x85, dataSize: 0x07, args: [0x00]) {
            st.dpiX = (Int(dpi[9]) << 8) | Int(dpi[10])
        }
        if let fw = transact(device: dev, cmdClass: 0x00, cmdId: 0x81, dataSize: 0x02) {
            st.firmwareVersion = String(format: "v%d.%02d", fw[8], fw[9])
        }
        return st
    }
}

// MARK: - Native macOS Menu Bar Application

final class AppDelegate: NSObject, NSApplicationDelegate {
    private var statusItem: NSStatusItem!
    private var timer: Timer?
    private let infoItem = NSMenuItem(title: "Razer Pro Click V2", action: nil, keyEquivalent: "")
    private let lastChargedItem = NSMenuItem(title: "Last Charged: --", action: nil, keyEquivalent: "")

    func applicationDidFinishLaunching(_ notification: Notification) {
        statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        statusItem.button?.title = "🖱 --%"

        let menu = NSMenu()
        infoItem.isEnabled = false
        lastChargedItem.isEnabled = false
        menu.addItem(infoItem)
        menu.addItem(lastChargedItem)
        menu.addItem(NSMenuItem.separator())

        let pollMenu = NSMenu()
        for hz in [125, 250, 500, 1000] {
            let item = NSMenuItem(title: "\(hz) Hz", action: #selector(setPollRate(_:)), keyEquivalent: "")
            item.tag = hz
            pollMenu.addItem(item)
        }
        let pollRoot = NSMenuItem(title: "Polling Rate", action: nil, keyEquivalent: "")
        menu.setSubmenu(pollMenu, for: pollRoot)
        menu.addItem(pollRoot)

        let dpiMenu = NSMenu()
        for dpi in [400, 800, 1200, 1600, 2400, 3200, 6400] {
            let item = NSMenuItem(title: "\(dpi) DPI", action: #selector(setDpi(_:)), keyEquivalent: "")
            item.tag = dpi
            dpiMenu.addItem(item)
        }
        let dpiRoot = NSMenuItem(title: "DPI Sensitivity", action: nil, keyEquivalent: "")
        menu.setSubmenu(dpiMenu, for: dpiRoot)
        menu.addItem(dpiRoot)

        let rgbMenu = NSMenu()
        let offRgb = NSMenuItem(title: "Off (Battery Saver)", action: #selector(setRgbOff), keyEquivalent: "")
        let specRgb = NSMenuItem(title: "Spectrum Cycling", action: #selector(setRgbSpectrum), keyEquivalent: "")
        let redRgb = NSMenuItem(title: "Static Red", action: #selector(setRgbRed), keyEquivalent: "")
        rgbMenu.addItem(offRgb)
        rgbMenu.addItem(specRgb)
        rgbMenu.addItem(redRgb)
        let rgbRoot = NSMenuItem(title: "Chroma RGB", action: nil, keyEquivalent: "")
        menu.setSubmenu(rgbMenu, for: rgbRoot)
        menu.addItem(rgbRoot)

        menu.addItem(NSMenuItem.separator())
        menu.addItem(NSMenuItem(title: "Refresh Now", action: #selector(refreshNow), keyEquivalent: "r"))
        menu.addItem(NSMenuItem(title: "Quit", action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q"))

        statusItem.menu = menu

        // Default to 250 Hz on startup
        DispatchQueue.global(qos: .utility).async {
            _ = RazerMacHid.setPollingRate(250)
            self.refreshNow()
        }

        timer = Timer.scheduledTimer(withTimeInterval: 30.0, repeats: true) { [weak self] _ in
            self?.refreshNow()
        }
    }

    @objc func setPollRate(_ sender: NSMenuItem) {
        let hz = sender.tag
        DispatchQueue.global(qos: .utility).async {
            _ = RazerMacHid.setPollingRate(hz)
            self.refreshNow()
        }
    }

    @objc func setDpi(_ sender: NSMenuItem) {
        let dpi = sender.tag
        DispatchQueue.global(qos: .utility).async {
            _ = RazerMacHid.setDpi(dpi)
            self.refreshNow()
        }
    }

    @objc func setRgbOff() {
        DispatchQueue.global(qos: .utility).async { _ = RazerMacHid.setChroma(mode: 0, r: 0, g: 0, b: 0) }
    }

    @objc func setRgbSpectrum() {
        DispatchQueue.global(qos: .utility).async { _ = RazerMacHid.setChroma(mode: 1, r: 0, g: 255, b: 0) }
    }

    @objc func setRgbRed() {
        DispatchQueue.global(qos: .utility).async { _ = RazerMacHid.setChroma(mode: 3, r: 255, g: 0, b: 0) }
    }

    @objc func refreshNow() {
        DispatchQueue.global(qos: .utility).async {
            let st = RazerMacHid.getStatus()
            DispatchQueue.main.async {
                guard let st = st else {
                    self.statusItem.button?.title = "🖱 --"
                    self.infoItem.title = "Razer Pro Click V2 (Disconnected)"
                    return
                }
                if st.isCharging {
                    let df = DateFormatter()
                    df.dateFormat = "yyyy-MM-dd HH:mm"
                    UserDefaults.standard.set(df.string(from: Date()), forKey: "LastChargedTime")
                }
                let savedCharged = UserDefaults.standard.string(forKey: "LastChargedTime") ?? "--"
                self.lastChargedItem.title = "Last Charged: \(savedCharged)"

                let chg = st.isCharging ? "⚡" : ""
                self.statusItem.button?.title = st.isAwake ? "🖱 \(st.batteryPercent)%\(chg)" : "🖱 Zz"
                self.infoItem.title = "\(st.deviceName) • \(st.pollingRateHz)Hz • \(st.dpiX) DPI"
            }
        }
    }
}

let app = NSApplication.shared
app.setActivationPolicy(.accessory)
let delegate = AppDelegate()
app.delegate = delegate
app.run()
