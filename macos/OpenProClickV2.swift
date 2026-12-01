import Foundation
import Cocoa
import CoreGraphics
import UniformTypeIdentifiers

struct RazerDeviceStatus {
    var deviceName = "Razer Pro Click V2"
    var connectionMode = "2.4GHz Wireless"
    var productId = 0x00D1
    var batteryRaw = 0
    var batteryPercent = 0
    var batteryMillivolts = 0
    var isCharging = false
    var pollingRateHz = 250
    var dpiX = 1600
    var dpiY = 1600
    var activeDpiStage = 3
    var dpiStages = [400, 800, 1600, 3200, 6400]
    var dpiStageCount = 5
    var idleTimeSeconds = 60
    var lowBatteryThresholdPercent = 15
    var firmwareVersion = "v1.00"
    var isAwake = false
    var isBluetooth = false
    var thumbButtonsMode = 3
    var thumbButtonsReversed = false
    var tiltWheelMode = 1
    var tiltWheelReversed = false
}

enum MacSystemHelper {
    static func primaryDisplayRefreshRate() -> Int {
        if let mode = CGDisplayCopyDisplayMode(CGMainDisplayID()), Int(mode.refreshRate.rounded()) > 0 {
            return Int(mode.refreshRate.rounded())
        }
        if let fps = NSScreen.main?.maximumFramesPerSecond, fps > 0 { return fps }
        return 60
    }

    static func closestSupportedPollingRate(forDisplayHz hz: Int) -> Int {
        [125, 250, 500, 1000].first { $0 >= hz } ?? 1000
    }
}

enum MacGameDetector {
    private static let gamePaths = [
        "/steamapps/common/", "/epic games/", "/gog.com/", "/crossover",
        "/whisky/", "/heroic/", "/mythic/", "/gameportingtoolkit", "/games/"
    ]

    private static func isWindowFullscreen(pid: pid_t) -> Bool {
        guard let screen = NSScreen.main,
              let list = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]] else { return false }
        let sw = screen.frame.width, sh = screen.frame.height
        return list.contains { w in
            guard let owner = w[kCGWindowOwnerPID as String] as? pid_t, owner == pid,
                  let layer = w[kCGWindowLayer as String] as? Int, layer == 0,
                  let dict = w[kCGWindowBounds as String] as? [String: Any],
                  let rect = CGRect(dictionaryRepresentation: dict as CFDictionary) else { return false }
            return rect.width >= sw - 2 && rect.height >= sh - 2
        }
    }

    private static func matches(_ set: Set<String>, _ name: String, _ exe: String, _ bid: String) -> Bool {
        set.contains {
            $0.caseInsensitiveCompare(name) == .orderedSame ||
            $0.caseInsensitiveCompare(exe) == .orderedSame ||
            (!bid.isEmpty && $0.caseInsensitiveCompare(bid) == .orderedSame)
        }
    }

    static func detectActiveGame(app: NSRunningApplication?, customGames: Set<String>, excludedApps: Set<String>) -> String? {
        guard let app = app, !app.isTerminated, app.activationPolicy == .regular else { return nil }
        let name = app.localizedName ?? app.bundleURL?.deletingPathExtension().lastPathComponent ?? ""
        let exeName = app.executableURL?.lastPathComponent ?? ""
        let bundleId = app.bundleIdentifier ?? ""
        if bundleId == "com.burakozyurek.openproclickv2" || matches(excludedApps, name, exeName, bundleId) { return nil }
        if matches(customGames, name, exeName, bundleId) { return name.isEmpty ? exeName : name }

        if let url = app.bundleURL {
            let lp = url.path.lowercased()
            if lp.hasPrefix("/system/") || lp.hasPrefix("/library/core") { return nil }
            if let cat = Bundle(url: url)?.object(forInfoDictionaryKey: "LSApplicationCategoryType") as? String,
               cat.lowercased().contains("public.app-category.games") {
                return name.isEmpty ? url.deletingPathExtension().lastPathComponent : name
            }
        }

        guard isWindowFullscreen(pid: app.processIdentifier) else { return nil }
        if let url = app.bundleURL {
            let lp = url.path.lowercased(), fallback = name.isEmpty ? url.deletingPathExtension().lastPathComponent : name
            if gamePaths.contains(where: lp.contains) { return fallback }
            let fwDir = url.appendingPathComponent("Contents/Frameworks")
            if ["UnityPlayer.dylib", "libsteam_api.dylib", "EOSSDK-Mac-Shipping.dylib"].contains(where: { FileManager.default.fileExists(atPath: fwDir.appendingPathComponent($0).path) }) {
                return fallback
            }
        }
        if let ep = app.executableURL?.path.lowercased() {
            if ep.contains("wine64-preloader") || ep.contains("wine-preloader") || ep.contains("-mac-shipping") {
                return name.isEmpty ? "Wine / Native Game" : name
            }
            if gamePaths.contains(where: ep.contains) { return name.isEmpty ? exeName : name }
        }
        return nil
    }
}

final class RazerMacHid {
    static let txId: UInt8 = 0x1F
    static let supportedPids: [Int: (String, String)] = [
        0x00D0: ("Razer Pro Click V2", "Wired USB-C"),
        0x00D1: ("Razer Pro Click V2", "2.4GHz Wireless"),
        0x00C7: ("Razer Pro Click V2 Vertical", "Wired USB-C"),
        0x00C8: ("Razer Pro Click V2 Vertical", "2.4GHz Wireless")
    ]
    static let buttonPairLabels = [
        "Horizontal: Scroll Left / Right", "Vertical: Scroll Down / Up",
        "Browser: Back / Forward (Default)", "Keyboard: Page Up / Page Down",
        "Keyboard: Home / End", "Keyboard: Arrow Up / Arrow Down",
        "Keyboard: Arrow Left / Arrow Right", "Media: Volume Down / Volume Up",
        "Media: Previous / Next Track", "Browser: Zoom Out / Zoom In (Cmd - / +)",
        "Browser: Zoom Out / Zoom In (Ctrl - / +)"
    ]
    private static let buttonPayloads: [([UInt8], [UInt8])] = [
        ([0x0E, 0x03, 0x68, 0x00, 0x14], [0x0E, 0x03, 0x69, 0x00, 0x14]),
        ([0x01, 0x01, 0x0A, 0x00, 0x00], [0x01, 0x01, 0x09, 0x00, 0x00]),
        ([0x01, 0x01, 0x04, 0x00, 0x00], [0x01, 0x01, 0x05, 0x00, 0x00]),
        ([0x02, 0x02, 0x00, 0x4B, 0x00], [0x02, 0x02, 0x00, 0x4E, 0x00]),
        ([0x02, 0x02, 0x00, 0x4A, 0x00], [0x02, 0x02, 0x00, 0x4D, 0x00]),
        ([0x02, 0x02, 0x00, 0x52, 0x00], [0x02, 0x02, 0x00, 0x51, 0x00]),
        ([0x02, 0x02, 0x00, 0x50, 0x00], [0x02, 0x02, 0x00, 0x4F, 0x00]),
        ([0x0A, 0x02, 0x00, 0xEA, 0x00], [0x0A, 0x02, 0x00, 0xE9, 0x00]),
        ([0x0A, 0x02, 0x00, 0xB6, 0x00], [0x0A, 0x02, 0x00, 0xB5, 0x00]),
        ([0x02, 0x02, 0x08, 0x56, 0x00], [0x02, 0x02, 0x08, 0x57, 0x00]),
        ([0x02, 0x02, 0x01, 0x56, 0x00], [0x02, 0x02, 0x01, 0x57, 0x00])
    ]
    private static let lock = NSLock()
    private static func withLock<T>(_ body: () -> T) -> T { lock.lock(); defer { lock.unlock() }; return body() }

    private static func transactLocked(_ cls: UInt8, _ cmd: UInt8, _ sz: UInt8, _ args: [UInt8] = [], retries: Int = 4) -> (resp: [UInt8]?, pid: Int, state: Int32) {
        var req = [UInt8](repeating: 0, count: 90)
        req[1] = txId; req[5] = sz; req[6] = cls; req[7] = cmd
        for i in 0..<min(args.count, 80) { req[8 + i] = args[i] }
        req[88] = req[2..<88].reduce(0, ^)

        var resp = [UInt8](repeating: 0, count: 90), pid: UInt16 = 0
        let rc = req.withUnsafeBufferPointer { rp in resp.withUnsafeMutableBufferPointer { wp in razer_mac_transact(&pid, rp.baseAddress, wp.baseAddress, Int32(retries)) } }
        return (rc == 1 ? resp : nil, Int(pid), rc)
    }

    static func decodePollingRate(_ c: UInt8) -> Int { [0x01: 1000, 0x02: 500, 0x04: 250, 0x08: 125][c] ?? 0 }
    static func encodePollingRate(_ hz: Int) -> UInt8 { [1000: 0x01, 500: 0x02, 250: 0x04, 125: 0x08][hz] ?? 0x04 }

    @discardableResult static func setPollingRate(_ hz: Int) -> Int? {
        withLock {
            guard transactLocked(0x00, 0x05, 0x01, [encodePollingRate(hz)]).state == 1 else { return nil }
            return transactLocked(0x00, 0x85, 0x01).resp.map { decodePollingRate($0[8]) } ?? hz
        }
    }

    @discardableResult static func setDpi(_ dpi: Int) -> Bool {
        withLock {
            let d = max(100, min(30000, dpi)), hi = UInt8(d >> 8), lo = UInt8(d & 0xFF)
            return transactLocked(0x04, 0x05, 0x07, [0x01, hi, lo, hi, lo, 0, 0]).state == 1
        }
    }

    @discardableResult static func setDpiStages(activeStageOneBased: Int, stages: [Int]) -> Bool {
        guard !stages.isEmpty && stages.count <= 5 else { return false }
        return withLock {
            let cnt = stages.count, act = max(1, min(cnt, activeStageOneBased))
            var args = [UInt8](repeating: 0, count: 0x26)
            args[0] = 0x01; args[1] = UInt8(act); args[2] = UInt8(cnt)
            for i in 0..<cnt {
                let v = max(100, min(30000, stages[i])), off = 3 + i * 7
                args[off] = UInt8(i + 1)
                args[off + 1] = UInt8(v >> 8); args[off + 2] = UInt8(v & 0xFF)
                args[off + 3] = UInt8(v >> 8); args[off + 4] = UInt8(v & 0xFF)
            }
            let ok = transactLocked(0x04, 0x06, 0x26, args).state == 1
            let ad = max(100, min(30000, stages[act - 1]))
            _ = transactLocked(0x04, 0x05, 0x07, [0x01, UInt8(ad >> 8), UInt8(ad & 0xFF), UInt8(ad >> 8), UInt8(ad & 0xFF), 0, 0])
            return ok
        }
    }

    @discardableResult static func setIdleTime(seconds: Int) -> Bool {
        withLock { let s = max(60, min(900, seconds)); return transactLocked(0x07, 0x03, 0x02, [UInt8(s >> 8), UInt8(s & 0xFF)]).state == 1 }
    }

    @discardableResult static func setLowBatteryThreshold(percent: Int) -> Bool {
        withLock { let p = max(5, min(30, percent)); return transactLocked(0x07, 0x01, 0x01, [UInt8((Double(p) * 2.55).rounded())]).state == 1 }
    }

    @discardableResult static func setChromaLighting(mode: Int, color: NSColor, brightness: UInt8) -> Bool {
        withLock {
            let c = color.usingColorSpace(.sRGB) ?? color
            let r = UInt8(max(0, min(255, Int((c.redComponent * 255).rounded()))))
            let g = UInt8(max(0, min(255, Int((c.greenComponent * 255).rounded()))))
            let b = UInt8(max(0, min(255, Int((c.blueComponent * 255).rounded()))))
            _ = transactLocked(0x0F, 0x04, 0x03, [0x01, 0x00, brightness])
            let args: [UInt8] = mode == 0 ? [1, 0, 0, 0, 0, 0] : mode == 1 ? [1, 0, 3, 0, 0, 0] : mode == 2 ? [1, 0, 4, 1, 0x28, 0] : mode == 3 ? [1, 0, 1, 0, 0, 1, r, g, b] : [1, 0, 2, 1, 0, 1, r, g, b]
            return transactLocked(0x0F, 0x02, UInt8(args.count), args).state == 1
        }
    }

    private static func matchAction(_ cat: UInt8, _ b2: UInt8, _ b3: UInt8, _ p: [UInt8]) -> Bool {
        let catOk = cat == p[0] || ((p[0] == 0x0E || p[0] == 0x01) && (cat == 0x0E || cat == 0x01))
        guard catOk && b2 == p[2] else { return false }
        if p[3] == 0x56 { return b3 == 0x56 || b3 == 0x2D }
        if p[3] == 0x57 { return b3 == 0x57 || b3 == 0x2E }
        return b3 == p[3]
    }

    private static func decodeButtonPair(_ cA: UInt8, _ b2A: UInt8, _ b3A: UInt8, _ cB: UInt8, _ b2B: UInt8, _ b3B: UInt8) -> (Int, Bool) {
        for (i, pair) in buttonPayloads.enumerated() {
            if matchAction(cA, b2A, b3A, pair.0) && matchAction(cB, b2B, b3B, pair.1) { return (i + 1, false) }
            if matchAction(cA, b2A, b3A, pair.1) && matchAction(cB, b2B, b3B, pair.0) { return (i + 1, true) }
        }
        return (0, false)
    }

    @discardableResult static func setButtonPairMode(isThumbSidePair: Bool, mode: Int, reversed: Bool) -> Bool {
        let pair = buttonPayloads[(mode >= 1 && mode <= buttonPayloads.count) ? mode - 1 : 2]
        let (actA, actB) = reversed ? (pair.1, pair.0) : (pair.0, pair.1)
        let (btnA, btnB): (UInt8, UInt8) = isThumbSidePair ? (0x04, 0x05) : (0x34, 0x35)
        return withLock {
            var ok = true
            for prof: UInt8 in [0x01, 0x00] {
                for layer: UInt8 in [0x00, 0x01] {
                    let r1 = transactLocked(0x02, 0x0C, 0x0A, [prof, btnA, layer] + actA + [0, 0])
                    let r2 = transactLocked(0x02, 0x0C, 0x0A, [prof, btnB, layer] + actB + [0, 0])
                    if prof == 0x01 && layer == 0x00 { ok = (r1.state == 1 && r2.state == 1) }
                }
            }
            return ok
        }
    }

    private static func tryBluetoothStatus(previous: RazerDeviceStatus?) -> RazerDeviceStatus? {
        var blePct: Int32 = -1, isVert: Int32 = 0
        guard razer_mac_query_ble_status(&blePct, &isVert) == 1 else { return nil }
        var st = previous ?? RazerDeviceStatus()
        st.deviceName = isVert != 0 ? "Razer Pro Click V2 Vertical" : "Razer Pro Click V2"
        st.connectionMode = "Bluetooth LE"; st.productId = 0xB71E
        let pct = blePct >= 0 ? Int(blePct) : (previous?.batteryPercent ?? 0)
        st.batteryPercent = pct; st.batteryRaw = Int((Double(pct) * 2.55).rounded()); st.batteryMillivolts = 0
        st.isCharging = false; st.pollingRateHz = 125; st.isAwake = true; st.isBluetooth = true
        if st.firmwareVersion.isEmpty { st.firmwareVersion = "BLE" }
        return st
    }

    static func getStatus(fullTelemetry: Bool, previous: RazerDeviceStatus?) -> RazerDeviceStatus? {
        withLock {
            let usbPid = Int(razer_mac_find_usb_pid())
            if usbPid == 0 { return tryBluetoothStatus(previous: previous) }

            let batRes = transactLocked(0x07, 0x80, 0x02)
            let resolvedPid = batRes.pid != 0 ? batRes.pid : usbPid
            guard let info = supportedPids[resolvedPid] else { return tryBluetoothStatus(previous: previous) }

            var st = (previous?.productId == resolvedPid ? previous : nil) ?? RazerDeviceStatus()
            st.deviceName = info.0; st.connectionMode = info.1; st.productId = resolvedPid; st.isBluetooth = false

            if let bat = batRes.resp {
                st.batteryRaw = Int(bat[9])
                st.batteryPercent = Int((Double(st.batteryRaw) / 2.55).rounded())
                st.isAwake = st.batteryRaw > 0 || resolvedPid == 0x00D0 || resolvedPid == 0x00C7
            } else { st.batteryRaw = 0; st.isAwake = false }

            if !st.isAwake { return tryBluetoothStatus(previous: previous) ?? st }

            if let chg = transactLocked(0x07, 0x84, 0x02).resp { st.isCharging = chg[9] != 0 }
            if let dpi = transactLocked(0x04, 0x85, 0x07, [0x00]).resp {
                st.dpiX = (Int(dpi[9]) << 8) | Int(dpi[10]); st.dpiY = (Int(dpi[11]) << 8) | Int(dpi[12])
            }
            if !fullTelemetry, let prev = previous, prev.productId == resolvedPid, !prev.firmwareVersion.isEmpty { return st }

            if let mv = transactLocked(0x07, 0x85, 0x04).resp { st.batteryMillivolts = ((Int(mv[9]) << 8) | Int(mv[10])) * 2 }
            if let poll = transactLocked(0x00, 0x85, 0x01).resp { st.pollingRateHz = decodePollingRate(poll[8]) }
            if let stg = transactLocked(0x04, 0x86, 0x26, [0x01]).resp {
                st.activeDpiStage = Int(stg[9])
                let cnt = min(5, Int(stg[10])); st.dpiStageCount = cnt
                var vals = [Int](repeating: 1600, count: 5)
                for i in 0..<cnt { let off = 11 + i * 7; vals[i] = (Int(stg[off + 1]) << 8) | Int(stg[off + 2]) }
                st.dpiStages = vals
            }
            if st.dpiStageCount == 0 { st.dpiStageCount = 5; st.activeDpiStage = 3; st.dpiStages = [400, 800, 1600, 3200, 6400] }
            if let idle = transactLocked(0x07, 0x83, 0x02).resp { st.idleTimeSeconds = (Int(idle[8]) << 8) | Int(idle[9]) }
            if let low = transactLocked(0x07, 0x81, 0x01).resp { st.lowBatteryThresholdPercent = Int((Double(low[8]) / 2.55 / 5.0).rounded()) * 5 }
            if let fw = transactLocked(0x00, 0x81, 0x02).resp { st.firmwareVersion = String(format: "v%d.%02d", fw[8], fw[9]) }

            if let r04 = transactLocked(0x02, 0x8C, 0x0A, [0x01, 0x04, 0x00]).resp,
               let r05 = transactLocked(0x02, 0x8C, 0x0A, [0x01, 0x05, 0x00]).resp {
                let dec = decodeButtonPair(r04[11], r04[13], r04[14], r05[11], r05[13], r05[14])
                if dec.0 > 0 { st.thumbButtonsMode = dec.0; st.thumbButtonsReversed = dec.1 }
            }
            if let r34 = transactLocked(0x02, 0x8C, 0x0A, [0x01, 0x34, 0x00]).resp,
               let r35 = transactLocked(0x02, 0x8C, 0x0A, [0x01, 0x35, 0x00]).resp {
                let dec = decodeButtonPair(r34[11], r34[13], r34[14], r35[11], r35[13], r35[14])
                if dec.0 > 0 { st.tiltWheelMode = dec.0; st.tiltWheelReversed = dec.1 }
            }
            return st
        }
    }
}

enum LaunchAtLoginManager {
    private static let label = "com.burakozyurek.openproclickv2"
    private static var plistURL: URL { FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Library/LaunchAgents/\(label).plist") }
    static var isEnabled: Bool { FileManager.default.fileExists(atPath: plistURL.path) }

    static func setEnabled(_ enable: Bool, startMinimized: Bool) {
        let fm = FileManager.default
        if !enable { try? fm.removeItem(at: plistURL); return }
        guard let execPath = Bundle.main.executablePath else { return }
        let dict: [String: Any] = ["Label": label, "ProgramArguments": startMinimized ? [execPath, "--tray"] : [execPath], "RunAtLoad": true, "ProcessType": "Interactive"]
        try? fm.createDirectory(at: plistURL.deletingLastPathComponent(), withIntermediateDirectories: true)
        if let data = try? PropertyListSerialization.data(fromPropertyList: dict, format: .xml, options: 0) { try? data.write(to: plistURL, options: .atomic) }
    }
}

final class FlippedView: NSView { override var isFlipped: Bool { true } }

final class CardView: NSView {
    override var isFlipped: Bool { true }
    override init(frame: NSRect) {
        super.init(frame: frame)
        wantsLayer = true
        layer?.backgroundColor = NSColor(srgbRed: 28/255, green: 30/255, blue: 35/255, alpha: 1).cgColor
        layer?.borderColor = NSColor(srgbRed: 48/255, green: 52/255, blue: 60/255, alpha: 1).cgColor
        layer?.borderWidth = 1; layer?.cornerRadius = 8
    }
    required init?(coder: NSCoder) { nil }
}

final class BatteryBarView: NSView {
    var percent = 0 { didSet { needsDisplay = true } }
    var isCharging = false { didSet { needsDisplay = true } }
    override func draw(_ dirtyRect: NSRect) {
        NSColor(srgbRed: 38/255, green: 43/255, blue: 52/255, alpha: 1).setFill()
        NSBezierPath(roundedRect: bounds, xRadius: 5, yRadius: 5).fill()
        let c = max(0, min(100, percent)), fw = bounds.width * CGFloat(c) / 100.0
        guard fw > 2 else { return }
        (isCharging ? NSColor(srgbRed: 0, green: 210/255, blue: 1, alpha: 1) : c <= 15 ? NSColor(srgbRed: 1, green: 75/255, blue: 75/255, alpha: 1) : c <= 35 ? NSColor(srgbRed: 1, green: 200/255, blue: 40/255, alpha: 1) : NSColor(srgbRed: 68/255, green: 214/255, blue: 44/255, alpha: 1)).setFill()
        NSBezierPath(roundedRect: NSRect(x: 0, y: 0, width: fw, height: bounds.height), xRadius: 5, yRadius: 5).fill()
    }
}

final class GameBoostToastBanner {
    private static var activePanel: NSPanel?
    private static var dismissWork: DispatchWorkItem?

    static func show(title: String, subtitle: String, activated: Bool) {
        dismissWork?.cancel(); activePanel?.orderOut(nil); activePanel = nil
        let w: CGFloat = 320, h: CGFloat = 62
        let vf = NSScreen.main?.visibleFrame ?? NSRect(x: 0, y: 0, width: 1440, height: 900)
        let panel = NSPanel(contentRect: NSRect(x: vf.maxX - w - 16, y: vf.maxY - h - 16, width: w, height: h), styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        panel.level = .statusBar; panel.isOpaque = false; panel.backgroundColor = .clear; panel.hasShadow = true
        panel.ignoresMouseEvents = true; panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]

        let card = CardView(frame: NSRect(x: 0, y: 0, width: w, height: h))
        let accent = activated ? NSColor(srgbRed: 230/255, green: 90/255, blue: 1, alpha: 1) : NSColor(srgbRed: 68/255, green: 214/255, blue: 44/255, alpha: 1)
        let stripe = NSView(frame: NSRect(x: 0, y: 0, width: 5, height: h))
        stripe.wantsLayer = true; stripe.layer?.backgroundColor = accent.cgColor; card.addSubview(stripe)

        var tx: CGFloat = 16
        if let icon = NSImage(named: "AppIcon") {
            let iv = NSImageView(frame: NSRect(x: 14, y: 13, width: 36, height: 36)); iv.image = icon; card.addSubview(iv); tx = 58
        }
        for (txt, y, font, col) in [(title, 10 as CGFloat, NSFont.boldSystemFont(ofSize: 12.5), accent), (subtitle, 33 as CGFloat, NSFont.systemFont(ofSize: 11.5), NSColor(srgbRed: 220/255, green: 224/255, blue: 232/255, alpha: 1))] {
            let l = NSTextField(labelWithString: txt)
            l.frame = NSRect(x: tx, y: y, width: w - tx - 10, height: 20); l.font = font; l.textColor = col; l.lineBreakMode = .byTruncatingTail
            card.addSubview(l)
        }
        panel.contentView = card; panel.orderFrontRegardless(); activePanel = panel
        let work = DispatchWorkItem { panel.orderOut(nil); if activePanel === panel { activePanel = nil } }
        dismissWork = work
        DispatchQueue.main.asyncAfter(deadline: .now() + 2.6, execute: work)
    }
}

final class DashboardWindowController: NSWindowController, NSWindowDelegate {
    private static let bgDark = NSColor(srgbRed: 16/255, green: 18/255, blue: 22/255, alpha: 1), razerGreen = NSColor(srgbRed: 68/255, green: 214/255, blue: 44/255, alpha: 1)
    private static let accentCyan = NSColor(srgbRed: 0, green: 210/255, blue: 1, alpha: 1), accentMagenta = NSColor(srgbRed: 230/255, green: 90/255, blue: 1, alpha: 1)
    private static let accentAmber = NSColor(srgbRed: 1, green: 195/255, blue: 50/255, alpha: 1), textPrimary = NSColor(srgbRed: 240/255, green: 242/255, blue: 245/255, alpha: 1)
    private static let textSecondary = NSColor(srgbRed: 150/255, green: 157/255, blue: 170/255, alpha: 1)
    private static let ctrlBg = NSColor(srgbRed: 36/255, green: 40/255, blue: 48/255, alpha: 1).cgColor, ctrlBorder = NSColor(srgbRed: 48/255, green: 52/255, blue: 60/255, alpha: 1).cgColor
    private static let pollRates = [125, 250, 500, 1000], defStages = [400, 800, 1600, 3200, 6400], idleMins = [1, 2, 3, 5, 10, 15], lowPcts = [5, 10, 15, 20, 25, 30], refSecs = [10, 30, 60, 300]

    private unowned let app: AppDelegate
    private var isPopulating = false, hasPendingChanges = false, customGamesModified = false, excludedAppsModified = false, activeDpiEdited = false, stagesEdited = false, chromaEdited = false
    private var stagedPollingRate = 250, selectedStageIndex = 2
    private var stagedCustomGames = Set<String>(), stagedExcludedApps = Set<String>()

    private var lblDeviceTitle: NSTextField!, lblConnectionBadge: NSTextField!, lblBatteryBig: NSTextField!, lblBatterySub: NSTextField!, lblLastChargedCard: NSTextField!, lblGameModePill: NSTextField!, lblGameBoostStatus: NSTextField!, lblBrightnessVal: NSTextField!, lblApplyStatus: NSTextField!
    private var batteryBar: BatteryBarView!, sldActiveDpi: NSSlider!, txtActiveDpi: NSTextField!, sldBrightness: NSSlider!, colorWell: NSColorWell!, btnManualGameMode: NSButton!, btnApply: NSButton!
    private var btnPollRates: [NSButton] = [], btnStages: [NSButton] = [], txtStages: [NSTextField] = []
    private var chkSyncMonitor: NSButton!, chkGameBoost: NSButton!, chkNotifyBoostOn: NSButton!, chkNotifyBoostOff: NSButton!, chkThumbReverse: NSButton!, chkTiltReverse: NSButton!, chkLowBatRedRgb: NSButton!, chkAutoStart: NSButton!, chkStartMinimized: NSButton!
    private var popThumbMode: NSPopUpButton!, popTiltMode: NSPopUpButton!, popIdleMinutes: NSPopUpButton!, popLowBatPct: NSPopUpButton!, popChromaEffect: NSPopUpButton!, popRefreshInterval: NSPopUpButton!

    init(app: AppDelegate) {
        self.app = app
        let win = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 880, height: 708), styleMask: [.titled, .closable, .miniaturizable], backing: .buffered, defer: false)
        win.title = "Razer Pro Click V2 — Hardware Control Center"; win.appearance = NSAppearance(named: .darkAqua)
        win.backgroundColor = Self.bgDark; win.isReleasedWhenClosed = false; win.center()
        super.init(window: win)
        win.delegate = self
        let root = FlippedView(frame: NSRect(x: 0, y: 0, width: 880, height: 708))
        win.contentView = root
        buildUi(in: root)
        refreshFromContext(forceReload: true)
    }

    required init?(coder: NSCoder) { nil }
    func windowWillClose(_ notification: Notification) { app.onDashboardClosed() }

    @discardableResult private func addLbl(_ p: NSView, _ t: String, _ x: CGFloat, _ y: CGFloat, _ w: CGFloat, _ h: CGFloat, _ font: NSFont, _ col: NSColor, _ align: NSTextAlignment = .left) -> NSTextField {
        let tf = NSTextField(labelWithString: t); tf.frame = NSRect(x: x, y: y, width: w, height: h)
        tf.font = font; tf.textColor = col; tf.alignment = align; tf.lineBreakMode = .byTruncatingTail
        p.addSubview(tf); return tf
    }

    @discardableResult private func addBtn(_ p: NSView, _ title: String, _ x: CGFloat, _ y: CGFloat, _ w: CGFloat, _ h: CGFloat, _ action: Selector, font: NSFont = .boldSystemFont(ofSize: 12), tag: Int = 0) -> NSButton {
        let b = NSButton(title: title, target: self, action: action)
        b.frame = NSRect(x: x, y: y, width: w, height: h); b.tag = tag; b.bezelStyle = .regularSquare; b.isBordered = false; b.wantsLayer = true
        b.layer?.backgroundColor = NSColor(srgbRed: 40/255, green: 45/255, blue: 55/255, alpha: 1).cgColor
        b.layer?.borderColor = NSColor(srgbRed: 58/255, green: 64/255, blue: 76/255, alpha: 1).cgColor
        b.layer?.borderWidth = 1; b.layer?.cornerRadius = 5; b.font = font; b.contentTintColor = Self.textPrimary
        p.addSubview(b); return b
    }

    private func addCheck(_ p: NSView, _ title: String, _ x: CGFloat, _ y: CGFloat, _ w: CGFloat, _ action: Selector = #selector(onControlEdited)) -> NSButton {
        let b = NSButton(checkboxWithTitle: title, target: self, action: action)
        b.frame = NSRect(x: x, y: y, width: w, height: 20); p.addSubview(b); return b
    }

    private func addPopUp(_ p: NSView, _ x: CGFloat, _ y: CGFloat, _ w: CGFloat, _ items: [String], _ action: Selector = #selector(onControlEdited)) -> NSPopUpButton {
        let pop = NSPopUpButton(frame: NSRect(x: x, y: y, width: w, height: 26), pullsDown: false)
        pop.addItems(withTitles: items); pop.target = self; pop.action = action; p.addSubview(pop); return pop
    }

    private func buildUi(in root: NSView) {
        let leftX: CGFloat = 16, rightX: CGFloat = 446, halfW: CGFloat = 418, fullW: CGFloat = 848
        let fSec = NSFont.boldSystemFont(ofSize: 11), fReg = NSFont.systemFont(ofSize: 12), fSm = NSFont.systemFont(ofSize: 11.5)

        let cardHero = CardView(frame: NSRect(x: leftX, y: 14, width: fullW, height: 102)); root.addSubview(cardHero)
        if let appIcon = NSImage(named: "AppIcon") {
            let iv = NSImageView(frame: NSRect(x: 16, y: 12, width: 48, height: 48)); iv.image = appIcon; iv.imageScaling = .scaleProportionallyUpOrDown; cardHero.addSubview(iv)
        }
        lblDeviceTitle = addLbl(cardHero, "Razer Pro Click V2", 76, 11, 236, 26, .boldSystemFont(ofSize: 18), Self.razerGreen)
        lblGameModePill = addLbl(cardHero, "GAME MODE: OFF", 316, 14, 160, 20, .boldSystemFont(ofSize: 10.5), Self.textSecondary, .center)
        lblGameModePill.wantsLayer = true; lblGameModePill.drawsBackground = true; lblGameModePill.backgroundColor = NSColor(srgbRed: 36/255, green: 40/255, blue: 48/255, alpha: 1)
        lblGameModePill.layer?.cornerRadius = 5
        lblConnectionBadge = addLbl(cardHero, "2.4GHz Wireless  •  PID_00D1  •  FW v1.00", 76, 41, 336, 18, fSm, Self.textSecondary)
        lblBatterySub = addLbl(cardHero, "Reading telemetry...", 416, 14, 300, 18, fSm, Self.textPrimary, .right)
        lblLastChargedCard = addLbl(cardHero, "Last Charged: --", 416, 41, 300, 18, fSm, Self.textSecondary, .right)
        lblBatteryBig = addLbl(cardHero, "--%", 720, 11, 112, 44, .boldSystemFont(ofSize: 28), Self.razerGreen, .right)
        batteryBar = BatteryBarView(frame: NSRect(x: 16, y: 74, width: fullW - 32, height: 12)); cardHero.addSubview(batteryBar)

        let cardPoll = CardView(frame: NSRect(x: leftX, y: 128, width: halfW, height: 226)); root.addSubview(cardPoll)
        addLbl(cardPoll, "POLLING RATE & GAME BOOST", 16, 12, 386, 18, fSec, Self.razerGreen)
        for (i, r) in Self.pollRates.enumerated() {
            btnPollRates.append(addBtn(cardPoll, "\(r) Hz", 16 + CGFloat(i) * 98, 36, 92, 32, #selector(onPollRateClicked(_:)), tag: r))
        }
        let dispHz = MacSystemHelper.primaryDisplayRefreshRate()
        chkSyncMonitor = addCheck(cardPoll, "Sync Desktop Rate with Display (\(dispHz) Hz → \(MacSystemHelper.closestSupportedPollingRate(forDisplayHz: dispHz)) Hz)", 16, 78, 386, #selector(onSyncMonitorChanged))
        chkGameBoost = addCheck(cardPoll, "Auto-Boost to 1000 Hz in Games (Desktop Apps Excluded)", 16, 103, 386)
        chkNotifyBoostOn = addCheck(cardPoll, "Notify When Activated", 16, 128, 185)
        chkNotifyBoostOff = addCheck(cardPoll, "Notify When Disabled", 214, 128, 185)
        lblGameBoostStatus = addLbl(cardPoll, "Game Mode: Standby", 16, 156, 252, 18, fSec, Self.razerGreen)
        btnManualGameMode = addBtn(cardPoll, "Manual: OFF", 278, 152, 124, 24, #selector(onManualGameModeClicked), font: .boldSystemFont(ofSize: 10.5))
        addBtn(cardPoll, "+ Add Game", 16, 184, 124, 28, #selector(onAddGameClicked), font: .systemFont(ofSize: 11))
        addBtn(cardPoll, "Exclude App", 147, 184, 124, 28, #selector(onExcludeAppClicked), font: .systemFont(ofSize: 11))
        addBtn(cardPoll, "Reset Lists", 278, 184, 124, 28, #selector(onClearGamesClicked), font: .systemFont(ofSize: 11))

        let cardDpi = CardView(frame: NSRect(x: rightX, y: 128, width: halfW, height: 226)); root.addSubview(cardDpi)
        addLbl(cardDpi, "DPI SENSITIVITY & ONBOARD STAGES", 16, 12, 386, 18, fSec, Self.razerGreen)
        addLbl(cardDpi, "Active Sensitivity (100 – 30,000 DPI):", 16, 42, 280, 20, fReg, Self.textSecondary)
        txtActiveDpi = NSTextField(string: "1600"); txtActiveDpi.frame = NSRect(x: 312, y: 39, width: 90, height: 24)
        txtActiveDpi.alignment = .center; txtActiveDpi.target = self; txtActiveDpi.action = #selector(onDpiTextChanged); cardDpi.addSubview(txtActiveDpi)
        sldActiveDpi = NSSlider(value: 1600, minValue: 100, maxValue: 30000, target: self, action: #selector(onDpiSliderChanged))
        sldActiveDpi.frame = NSRect(x: 16, y: 76, width: 386, height: 24); cardDpi.addSubview(sldActiveDpi)
        addLbl(cardDpi, "Onboard Hardware Stages (click stage to activate):", 16, 114, 386, 18, fSm, Self.textSecondary)
        for i in 0..<5 {
            let sx = 16 + CGFloat(i) * 78
            btnStages.append(addBtn(cardDpi, "Stage \(i + 1)", sx, 140, 74, 28, #selector(onStageButtonClicked(_:)), font: .boldSystemFont(ofSize: 10.5), tag: i))
            let tf = NSTextField(string: "\(Self.defStages[i])"); tf.frame = NSRect(x: sx, y: 176, width: 74, height: 24)
            tf.alignment = .center; tf.target = self; tf.action = #selector(onStageTextChanged); cardDpi.addSubview(tf); txtStages.append(tf)
        }
        updateStageHighlights()

        let cardBtn = CardView(frame: NSRect(x: leftX, y: 366, width: fullW, height: 106)); root.addSubview(cardBtn)
        addLbl(cardBtn, "ONBOARD HARDWARE BUTTON REMAPPING (STORED IN MOUSE FLASH)", 16, 12, 600, 18, fSec, Self.razerGreen)
        addLbl(cardBtn, "Thumb Side Buttons (Buttons 4 & 5)", 16, 38, 290, 20, fReg, Self.textPrimary)
        chkThumbReverse = addCheck(cardBtn, "Reverse", 336, 38, 76)
        popThumbMode = addPopUp(cardBtn, 16, 62, 392, RazerMacHid.buttonPairLabels)
        addLbl(cardBtn, "Scroll Wheel Tilt (Left & Right Tilt)", 440, 38, 290, 20, fReg, Self.textPrimary)
        chkTiltReverse = addCheck(cardBtn, "Reverse", 760, 38, 76)
        popTiltMode = addPopUp(cardBtn, 440, 62, 392, RazerMacHid.buttonPairLabels)

        let cardChroma = CardView(frame: NSRect(x: leftX, y: 484, width: halfW, height: 158)); root.addSubview(cardChroma)
        addLbl(cardChroma, "CHROMA UNDERGLOW LIGHTING", 16, 12, 386, 18, fSec, Self.razerGreen)
        addLbl(cardChroma, "Effect:", 16, 42, 56, 20, fReg, Self.textSecondary)
        popChromaEffect = addPopUp(cardChroma, 76, 38, 256, ["Off (Battery Saver)", "Spectrum Cycling", "Wave", "Static Color", "Breathing Color"], #selector(onChromaEdited))
        colorWell = NSColorWell(frame: NSRect(x: 342, y: 38, width: 60, height: 26)); colorWell.color = Self.razerGreen; colorWell.target = self; colorWell.action = #selector(onChromaEdited); cardChroma.addSubview(colorWell)
        addLbl(cardChroma, "Brightness:", 16, 82, 74, 20, fReg, Self.textSecondary)
        sldBrightness = NSSlider(value: 100, minValue: 0, maxValue: 100, target: self, action: #selector(onBrightnessChanged))
        sldBrightness.frame = NSRect(x: 94, y: 80, width: 258, height: 22); cardChroma.addSubview(sldBrightness)
        lblBrightnessVal = addLbl(cardChroma, "100%", 356, 82, 46, 20, fReg, Self.textPrimary, .right)
        chkLowBatRedRgb = addCheck(cardChroma, "Red RGB Alert When Below Low-Battery Threshold", 16, 118, 386)

        let cardPower = CardView(frame: NSRect(x: rightX, y: 484, width: halfW, height: 158)); root.addSubview(cardPower)
        addLbl(cardPower, "POWER SAVING & MENU BAR", 16, 12, 386, 18, fSec, Self.razerGreen)
        addLbl(cardPower, "Idle Sleep:", 16, 42, 68, 20, fReg, Self.textSecondary)
        popIdleMinutes = addPopUp(cardPower, 88, 38, 106, ["1 min", "2 min", "3 min", "5 min", "10 min", "15 min"])
        addLbl(cardPower, "Low Bat Warn:", 210, 42, 88, 20, fReg, Self.textSecondary)
        popLowBatPct = addPopUp(cardPower, 302, 38, 100, ["5%", "10%", "15%", "20%", "25%", "30%"])
        addLbl(cardPower, "Telemetry Poll:", 16, 82, 98, 20, fReg, Self.textSecondary)
        popRefreshInterval = addPopUp(cardPower, 118, 78, 284, ["Every 10 Seconds", "Every 30 Seconds", "Every 1 Minute", "Every 5 Minutes"])
        chkAutoStart = addCheck(cardPower, "Start at Login", 16, 118, 170)
        chkStartMinimized = addCheck(cardPower, "Start Minimized to Menu Bar", 196, 118, 210)

        let barY: CGFloat = 656
        addBtn(root, "Refresh", leftX, barY, 104, 36, #selector(onRefreshClicked))
        lblApplyStatus = addLbl(root, "Synced with mouse", leftX + 116, barY + 9, 465, 20, fSm, Self.textSecondary)
        addBtn(root, "Defaults", leftX + fullW - 254, barY, 114, 36, #selector(onDefaultsClicked))
        btnApply = addBtn(root, "Apply Changes", leftX + fullW - 132, barY, 132, 36, #selector(onApplyClicked))
        btnApply.layer?.backgroundColor = Self.razerGreen.cgColor; btnApply.layer?.borderColor = Self.razerGreen.cgColor; btnApply.contentTintColor = .black
    }

    private func styleToggleGroup(_ btns: [NSButton], activeIdx: Int, inactiveFg: NSColor) {
        for (i, b) in btns.enumerated() {
            let on = (i == activeIdx)
            b.layer?.backgroundColor = on ? Self.razerGreen.cgColor : Self.ctrlBg
            b.layer?.borderColor = on ? Self.razerGreen.cgColor : Self.ctrlBorder
            b.contentTintColor = on ? .black : inactiveFg
        }
    }
    private func updatePollHighlights() { styleToggleGroup(btnPollRates, activeIdx: Self.pollRates.firstIndex(of: stagedPollingRate) ?? 1, inactiveFg: Self.textPrimary) }
    private func updateStageHighlights() { styleToggleGroup(btnStages, activeIdx: selectedStageIndex, inactiveFg: Self.textSecondary) }
    private func markPending(_ msg: String = "Unsaved changes — click Apply Changes to save") { guard !isPopulating else { return }; hasPendingChanges = true; lblApplyStatus.stringValue = msg; lblApplyStatus.textColor = Self.accentAmber }

    @objc private func onControlEdited() { markPending() }
    @objc private func onChromaEdited() { guard !isPopulating else { return }; chromaEdited = true; markPending() }
    @objc private func onStageTextChanged() { guard !isPopulating else { return }; stagesEdited = true; markPending() }
    @objc private func onBrightnessChanged() { guard !isPopulating else { return }; lblBrightnessVal.stringValue = "\(Int(sldBrightness.doubleValue.rounded()))%"; chromaEdited = true; markPending() }

    @objc private func onPollRateClicked(_ sender: NSButton) {
        guard !isPopulating else { return }
        stagedPollingRate = sender.tag; isPopulating = true; chkSyncMonitor.state = .off; isPopulating = false
        updatePollHighlights(); markPending("Pending polling rate change — click Apply Changes to save")
    }

    @objc private func onSyncMonitorChanged() {
        guard !isPopulating else { return }
        if chkSyncMonitor.state == .on { stagedPollingRate = MacSystemHelper.closestSupportedPollingRate(forDisplayHz: MacSystemHelper.primaryDisplayRefreshRate()); updatePollHighlights() }
        markPending()
    }

    @objc private func onDpiSliderChanged() {
        guard !isPopulating else { return }
        let s = max(100, min(30000, Int((sldActiveDpi.doubleValue / 50.0).rounded()) * 50))
        isPopulating = true; txtActiveDpi.stringValue = "\(s)"; isPopulating = false; activeDpiEdited = true; markPending()
    }

    @objc private func onDpiTextChanged() {
        guard !isPopulating else { return }
        let v = max(100, min(30000, Int(txtActiveDpi.stringValue) ?? 1600))
        isPopulating = true; txtActiveDpi.stringValue = "\(v)"; sldActiveDpi.integerValue = v; isPopulating = false; activeDpiEdited = true; markPending()
    }

    @objc private func onStageButtonClicked(_ sender: NSButton) {
        guard !isPopulating else { return }
        selectedStageIndex = sender.tag; updateStageHighlights()
        let v = max(100, min(30000, Int(txtStages[selectedStageIndex].stringValue) ?? 1600))
        isPopulating = true; txtActiveDpi.stringValue = "\(v)"; sldActiveDpi.integerValue = v; isPopulating = false
        stagesEdited = true; activeDpiEdited = true; markPending()
    }

    private func pickApp(isExclude: Bool) {
        let p = NSOpenPanel()
        p.title = isExclude ? "Select a Desktop App (.app) to Never Trigger Game Boost" : "Select a macOS Game (.app) to Trigger 1000 Hz Polling Rate"
        p.allowedContentTypes = [.applicationBundle, .unixExecutable]; p.allowsMultipleSelection = false; p.directoryURL = URL(fileURLWithPath: "/Applications")
        guard p.runModal() == .OK, let url = p.url else { return }
        let nm = url.deletingPathExtension().lastPathComponent
        guard !nm.isEmpty else { return }
        if isExclude { stagedCustomGames.remove(nm); stagedExcludedApps.insert(nm) } else { stagedExcludedApps.remove(nm); stagedCustomGames.insert(nm) }
        customGamesModified = true; excludedAppsModified = true
        markPending(isExclude ? "Excluded '\(nm)' — click Apply Changes" : "Added '\(nm)' to games — click Apply Changes")
    }

    @objc private func onManualGameModeClicked() { app.setManualGameBoost(!app.manualGameBoostEnabled); refreshFromContext(forceReload: false) }
    @objc private func onAddGameClicked() { pickApp(isExclude: false) }
    @objc private func onExcludeAppClicked() { pickApp(isExclude: true) }
    @objc private func onClearGamesClicked() { stagedCustomGames.removeAll(); stagedExcludedApps.removeAll(); customGamesModified = true; excludedAppsModified = true; markPending("Reset custom game & excluded app lists — click Apply Changes") }
    @objc private func onRefreshClicked() { app.forceRefreshSync(fullTelemetry: true); refreshFromContext(forceReload: true); lblApplyStatus.stringValue = "Telemetry refreshed from mouse"; lblApplyStatus.textColor = Self.textSecondary }

    @objc private func onDefaultsClicked() {
        isPopulating = true
        stagedPollingRate = 250; chkSyncMonitor.state = .off; chkGameBoost.state = .on; chkNotifyBoostOn.state = .on; chkNotifyBoostOff.state = .on; updatePollHighlights()
        stagedCustomGames.removeAll(); stagedExcludedApps.removeAll(); customGamesModified = true; excludedAppsModified = true
        for i in 0..<5 { txtStages[i].stringValue = "\(Self.defStages[i])" }
        selectedStageIndex = 2; updateStageHighlights(); txtActiveDpi.stringValue = "1600"; sldActiveDpi.integerValue = 1600; activeDpiEdited = true; stagesEdited = true
        popThumbMode.selectItem(at: 2); chkThumbReverse.state = .off; popTiltMode.selectItem(at: 0); chkTiltReverse.state = .off
        popIdleMinutes.selectItem(at: 0); popLowBatPct.selectItem(at: 2); popChromaEffect.selectItem(at: 1); colorWell.color = Self.razerGreen
        sldBrightness.integerValue = 100; lblBrightnessVal.stringValue = "100%"; chkLowBatRedRgb.state = .on; chromaEdited = true
        chkAutoStart.state = .off; chkStartMinimized.state = .on; popRefreshInterval.selectItem(at: 1)
        isPopulating = false; markPending("Defaults loaded — click Apply Changes to write to mouse")
    }

    @objc private func onApplyClicked() {
        window?.makeFirstResponder(nil); btnApply.isEnabled = false
        lblApplyStatus.stringValue = "Applying settings to mouse..."; lblApplyStatus.textColor = Self.accentCyan

        let prev = app.currentStatus
        let syncMon = chkSyncMonitor.state == .on, boost = chkGameBoost.state == .on, notifyOn = chkNotifyBoostOn.state == .on, notifyOff = chkNotifyBoostOff.state == .on
        let pollRate = stagedPollingRate, doStages = stagesEdited, doDpi = activeDpiEdited, doChroma = chromaEdited
        let activeDpi = max(100, min(30000, Int(txtActiveDpi.stringValue) ?? Int(sldActiveDpi.doubleValue.rounded())))
        let stageIdx = selectedStageIndex + 1, stageVals = txtStages.map { max(100, min(30000, Int($0.stringValue) ?? 1600)) }
        let thumbM = popThumbMode.indexOfSelectedItem + 1, thumbRev = chkThumbReverse.state == .on
        let tiltM = popTiltMode.indexOfSelectedItem + 1, tiltRev = chkTiltReverse.state == .on
        let idleSecs = Self.idleMins[max(0, popIdleMinutes.indexOfSelectedItem)] * 60
        let lowPct = Self.lowPcts[max(0, popLowBatPct.indexOfSelectedItem)]
        let chromaM = max(0, popChromaEffect.indexOfSelectedItem), chromaCol = colorWell.color, brightPct = Int(sldBrightness.doubleValue.rounded()), lowRed = chkLowBatRedRgb.state == .on
        let autoStart = chkAutoStart.state == .on, startMin = chkStartMinimized.state == .on, refSec = Self.refSecs[max(0, popRefreshInterval.indexOfSelectedItem)]
        let gamesMod = customGamesModified, gamesCopy = stagedCustomGames, exclMod = excludedAppsModified, exclCopy = stagedExcludedApps

        DispatchQueue.global(qos: .userInitiated).async {
            DispatchQueue.main.sync {
                if gamesMod { self.app.setCustomGames(gamesCopy) }
                if exclMod { self.app.setExcludedApps(exclCopy) }
                self.app.setGameBoostNotifications(notifyOn: notifyOn, notifyOff: notifyOff)
                self.app.setGameBoost(boost, refresh: false); self.app.setSyncWithDisplay(syncMon, refresh: false)
                if !syncMon { self.app.setDesktopPollingRate(pollRate, refresh: false) }
                self.app.setLowBatRedRgb(lowRed)
                if doChroma { self.app.setPreferredChroma(effect: chromaM, color: chromaCol, brightness: brightPct) }
            }
            if doStages { _ = RazerMacHid.setDpiStages(activeStageOneBased: stageIdx, stages: stageVals) }
            if doDpi { _ = RazerMacHid.setDpi(activeDpi) }
            if thumbM >= 1 { _ = RazerMacHid.setButtonPairMode(isThumbSidePair: true, mode: thumbM, reversed: thumbRev) }
            if tiltM >= 1 { _ = RazerMacHid.setButtonPairMode(isThumbSidePair: false, mode: tiltM, reversed: tiltRev) }
            if prev == nil || prev?.idleTimeSeconds != idleSecs { _ = RazerMacHid.setIdleTime(seconds: idleSecs) }
            if prev == nil || prev?.lowBatteryThresholdPercent != lowPct { _ = RazerMacHid.setLowBatteryThreshold(percent: lowPct) }
            if doChroma { _ = RazerMacHid.setChromaLighting(mode: chromaM, color: chromaCol, brightness: UInt8((Double(brightPct) * 2.55).rounded())) }

            let fresh = RazerMacHid.getStatus(fullTelemetry: true, previous: prev)
            DispatchQueue.main.async {
                self.app.setStartMinimized(startMin); self.app.setAutoStart(autoStart); self.app.setRefreshInterval(refSec)
                self.hasPendingChanges = false; self.activeDpiEdited = false; self.stagesEdited = false; self.chromaEdited = false; self.customGamesModified = false; self.excludedAppsModified = false
                self.app.applyPolledStatus(fresh); self.refreshFromContext(forceReload: true); self.btnApply.isEnabled = true
                let bt = fresh?.isBluetooth == true
                self.lblApplyStatus.stringValue = bt ? "App preferences saved (use 2.4GHz or USB-C to write hardware settings)" : "All settings applied and saved"
                self.lblApplyStatus.textColor = bt ? Self.accentAmber : Self.razerGreen
            }
        }
    }

    func refreshFromContext(forceReload: Bool) {
        isPopulating = true; defer { isPopulating = false }
        let st = app.currentStatus
        let active = app.isGameBoostActive
        lblGameModePill.stringValue = active ? (app.manualGameBoostEnabled ? "GAME MODE: MANUAL" : "GAME MODE: AUTO") : "GAME MODE: OFF"
        lblGameModePill.textColor = active ? .black : Self.textSecondary
        lblGameModePill.backgroundColor = active ? Self.accentMagenta : NSColor(srgbRed: 36/255, green: 40/255, blue: 48/255, alpha: 1)
        btnManualGameMode.title = app.manualGameBoostEnabled ? "Manual: ON" : "Manual: OFF"
        btnManualGameMode.layer?.backgroundColor = app.manualGameBoostEnabled ? Self.accentMagenta.cgColor : Self.ctrlBg
        btnManualGameMode.layer?.borderColor = app.manualGameBoostEnabled ? Self.accentMagenta.cgColor : Self.ctrlBorder
        btnManualGameMode.contentTintColor = app.manualGameBoostEnabled ? .black : Self.textPrimary

        lblGameBoostStatus.stringValue = app.manualGameBoostEnabled ? "Game Mode: ACTIVE (Manual 1000 Hz)"
            : !app.autoGameBoostEnabled ? "Game Mode: Auto Off (Standby)"
            : (active && app.activeGameName != nil) ? "Game Mode: ACTIVE (Auto — \(app.activeGameName!))"
            : "Game Mode: Standby (\(app.desktopPollingRate) Hz → 1000 Hz)"
        lblGameBoostStatus.textColor = active ? Self.accentMagenta : (app.autoGameBoostEnabled ? Self.razerGreen : Self.textSecondary)
        lblLastChargedCard.stringValue = "Last Charged: \(app.lastChargedTime.isEmpty ? "Not recorded yet" : app.lastChargedTime)"

        if let st = st {
            lblDeviceTitle.stringValue = st.deviceName
            lblConnectionBadge.stringValue = st.isBluetooth ? "Bluetooth LE (HOGP)  •  Onboard Profile Active" : String(format: "%@  •  PID_%04X  •  FW %@", st.connectionMode, st.productId, st.firmwareVersion)
            let p = app.displayedBatteryPercent
            batteryBar.percent = p; batteryBar.isCharging = st.isCharging; lblBatteryBig.stringValue = "\(p)%"
            lblBatteryBig.textColor = st.isCharging ? Self.accentCyan : (p <= 15 ? NSColor(srgbRed: 1, green: 80/255, blue: 80/255, alpha: 1) : Self.razerGreen)
            lblBatterySub.stringValue = st.isBluetooth ? "Bluetooth Battery Service  •  ~125 Hz BLE"
                : "\((!st.isAwake && st.batteryRaw == 0) ? "Sleeping (Idle)" : (st.isCharging ? "Charging" : "Discharging"))\(st.batteryMillivolts > 0 ? String(format: "  •  %.2f V (%d mV)", Double(st.batteryMillivolts) / 1000.0, st.batteryMillivolts) : "")  •  Raw \(st.batteryRaw)/255"
        } else {
            lblDeviceTitle.stringValue = "Razer Pro Click V2 (Disconnected)"
            lblConnectionBadge.stringValue = "Connect via 2.4GHz USB receiver, USB-C cable, or Bluetooth LE"
            lblBatteryBig.stringValue = "--%"; lblBatterySub.stringValue = "Device not found"; batteryBar.percent = 0
        }

        if !forceReload && hasPendingChanges { return }
        hasPendingChanges = false; stagedCustomGames = app.customGames; stagedExcludedApps = app.excludedApps
        chkAutoStart.state = LaunchAtLoginManager.isEnabled ? .on : .off; chkStartMinimized.state = app.startMinimized ? .on : .off
        chkSyncMonitor.state = app.syncWithDisplay ? .on : .off; chkGameBoost.state = app.autoGameBoostEnabled ? .on : .off
        chkNotifyBoostOn.state = app.notifyGameBoostOn ? .on : .off; chkNotifyBoostOff.state = app.notifyGameBoostOff ? .on : .off
        popChromaEffect.selectItem(at: max(0, min(4, app.preferredChromaEffect))); colorWell.color = app.preferredChromaColor
        sldBrightness.integerValue = app.preferredChromaBrightness; lblBrightnessVal.stringValue = "\(app.preferredChromaBrightness)%"
        chkLowBatRedRgb.state = app.lowBatRedRgbEnabled ? .on : .off
        popRefreshInterval.selectItem(at: Self.refSecs.firstIndex(of: app.refreshSeconds) ?? 1)
        stagedPollingRate = (st != nil && !app.isGameBoostActive && (st?.pollingRateHz ?? 0) > 0) ? (st?.pollingRateHz ?? app.desktopPollingRate) : app.desktopPollingRate
        updatePollHighlights()

        if let st = st {
            if st.dpiX >= 100 && st.dpiX <= 30000 { sldActiveDpi.integerValue = st.dpiX; txtActiveDpi.stringValue = "\(st.dpiX)" }
            for i in 0..<5 { txtStages[i].stringValue = "\(i < st.dpiStages.count ? st.dpiStages[i] : 1600)" }
            if st.activeDpiStage >= 1 && st.activeDpiStage <= 5 { selectedStageIndex = st.activeDpiStage - 1 }
            updateStageHighlights()
            if st.thumbButtonsMode >= 1 && st.thumbButtonsMode <= RazerMacHid.buttonPairLabels.count { popThumbMode.selectItem(at: st.thumbButtonsMode - 1) }
            chkThumbReverse.state = st.thumbButtonsReversed ? .on : .off
            if st.tiltWheelMode >= 1 && st.tiltWheelMode <= RazerMacHid.buttonPairLabels.count { popTiltMode.selectItem(at: st.tiltWheelMode - 1) }
            chkTiltReverse.state = st.tiltWheelReversed ? .on : .off
            if let mi = Self.idleMins.firstIndex(of: Int((Double(st.idleTimeSeconds) / 60.0).rounded())) { popIdleMinutes.selectItem(at: mi) }
            if let pi = Self.lowPcts.firstIndex(of: st.lowBatteryThresholdPercent) { popLowBatPct.selectItem(at: pi) }
        }
    }
}

final class AppDelegate: NSObject, NSApplicationDelegate {
    private static let dateFmt: DateFormatter = { let df = DateFormatter(); df.dateFormat = "yyyy-MM-dd HH:mm"; return df }()
    private var statusItem: NSStatusItem!, refreshTimer: Timer?, dashboardController: DashboardWindowController?, pollInFlight = false
    private let headerItem = NSMenuItem(title: "Razer Pro Click V2", action: nil, keyEquivalent: ""), batteryItem = NSMenuItem(title: "Battery: Reading...", action: nil, keyEquivalent: "")
    private let lastChargedItem = NSMenuItem(title: "Last Charged: --", action: nil, keyEquivalent: ""), detailsItem = NSMenuItem(title: "Poll: -- Hz | ---- DPI", action: nil, keyEquivalent: ""), gameStateItem = NSMenuItem(title: "Game Boost: Standby", action: nil, keyEquivalent: "")

    private var rateMenuItems: [Int: NSMenuItem] = [:], dpiMenuItems: [Int: NSMenuItem] = [:], idleMenuItems: [Int: NSMenuItem] = [:]
    private var lowBatMenuItems: [Int: NSMenuItem] = [:], thumbMenuItems: [Int: NSMenuItem] = [:], tiltMenuItems: [Int: NSMenuItem] = [:], refreshMenuItems: [Int: NSMenuItem] = [:]
    private var syncDisplayMenuItem: NSMenuItem!, manualGameBoostMenuItem: NSMenuItem!, gameBoostMenuItem: NSMenuItem!, notifyBoostOnMenuItem: NSMenuItem!, notifyBoostOffMenuItem: NSMenuItem!, autoStartMenuItem: NSMenuItem!, startMinMenuItem: NSMenuItem!

    private(set) var currentStatus: RazerDeviceStatus?
    private var lastValidBattery = -1, lastChargedWriteDate: Date = .distantPast, isLowBatteryRgbActive = false
    private(set) var desktopPollingRate = 250, refreshSeconds = 30, preferredChromaEffect = 1, preferredChromaBrightness = 100
    private(set) var manualGameBoostEnabled = false, autoGameBoostEnabled = true, notifyGameBoostOn = true, notifyGameBoostOff = true, syncWithDisplay = false, startMinimized = true, lowBatRedRgbEnabled = true, isGameBoostActive = false
    private(set) var preferredChromaColor = NSColor(srgbRed: 68/255, green: 214/255, blue: 44/255, alpha: 1), lastChargedTime = "", activeGameName: String?
    private(set) var customGames: Set<String> = [], excludedApps: Set<String> = []

    var displayedBatteryPercent: Int { (currentStatus.map { $0.isAwake || lastValidBattery < 0 } ?? false) ? (currentStatus?.batteryPercent ?? 0) : max(0, lastValidBattery) }

    func applicationDidFinishLaunching(_ notification: Notification) {
        if let appIcon = NSImage(named: "AppIcon") { NSApp.applicationIconImage = appIcon }
        loadPreferences()
        if syncWithDisplay { desktopPollingRate = MacSystemHelper.closestSupportedPollingRate(forDisplayHz: MacSystemHelper.primaryDisplayRefreshRate()) }
        buildMenuBar()
        DispatchQueue.global(qos: .utility).async {
            _ = RazerMacHid.setPollingRate(self.desktopPollingRate)
            let st = RazerMacHid.getStatus(fullTelemetry: true, previous: nil)
            DispatchQueue.main.async { self.applyPolledStatus(st) }
        }
        scheduleTimer()
        NSWorkspace.shared.notificationCenter.addObserver(self, selector: #selector(onActiveAppChanged(_:)), name: NSWorkspace.didActivateApplicationNotification, object: nil)
        NotificationCenter.default.addObserver(self, selector: #selector(onScreenParamsChanged), name: NSApplication.didChangeScreenParametersNotification, object: nil)
        let args = CommandLine.arguments
        if args.contains("--gui") || args.contains("-gui") || (!(args.contains("--tray") || args.contains("-tray")) && !startMinimized) { openDashboard() }
    }

    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool { openDashboard(); return true }

    private func loadPreferences() {
        let d = UserDefaults.standard
        let pr = d.integer(forKey: "PreferredPollingRate"); if [125, 250, 500, 1000].contains(pr) { desktopPollingRate = pr }
        let rs = d.integer(forKey: "RefreshSeconds"); if rs >= 5 { refreshSeconds = rs }
        if d.object(forKey: "ManualGameBoost") != nil { manualGameBoostEnabled = d.bool(forKey: "ManualGameBoost") }
        if d.object(forKey: "AutoGameBoost") != nil { autoGameBoostEnabled = d.bool(forKey: "AutoGameBoost") }
        if d.object(forKey: "NotifyGameBoostOn") != nil { notifyGameBoostOn = d.bool(forKey: "NotifyGameBoostOn") }
        if d.object(forKey: "NotifyGameBoostOff") != nil { notifyGameBoostOff = d.bool(forKey: "NotifyGameBoostOff") }
        if d.object(forKey: "SyncDisplayRefresh") != nil { syncWithDisplay = d.bool(forKey: "SyncDisplayRefresh") }
        if d.object(forKey: "StartMinimized") != nil { startMinimized = d.bool(forKey: "StartMinimized") }
        if d.object(forKey: "ChromaEffect") != nil { preferredChromaEffect = d.integer(forKey: "ChromaEffect") }
        if d.object(forKey: "ChromaBrightness") != nil { preferredChromaBrightness = max(0, min(100, d.integer(forKey: "ChromaBrightness"))) }
        if d.object(forKey: "LowBatRedRgb") != nil { lowBatRedRgbEnabled = d.bool(forKey: "LowBatRedRgb") }
        if let r = d.object(forKey: "ChromaR") as? Double, let g = d.object(forKey: "ChromaG") as? Double, let b = d.object(forKey: "ChromaB") as? Double {
            preferredChromaColor = NSColor(srgbRed: r, green: g, blue: b, alpha: 1)
        }
        lastChargedTime = d.string(forKey: "LastChargedTime") ?? ""
        if let arr = d.stringArray(forKey: "CustomGames") { customGames = Set(arr) }
        if let arr = d.stringArray(forKey: "ExcludedApps") { excludedApps = Set(arr) }
    }

    private func savePreferences() {
        let d = UserDefaults.standard, c = preferredChromaColor.usingColorSpace(.sRGB) ?? preferredChromaColor
        d.set(desktopPollingRate, forKey: "PreferredPollingRate"); d.set(refreshSeconds, forKey: "RefreshSeconds")
        d.set(manualGameBoostEnabled, forKey: "ManualGameBoost")
        d.set(autoGameBoostEnabled, forKey: "AutoGameBoost"); d.set(notifyGameBoostOn, forKey: "NotifyGameBoostOn"); d.set(notifyGameBoostOff, forKey: "NotifyGameBoostOff")
        d.set(syncWithDisplay, forKey: "SyncDisplayRefresh"); d.set(startMinimized, forKey: "StartMinimized")
        d.set(preferredChromaEffect, forKey: "ChromaEffect"); d.set(preferredChromaBrightness, forKey: "ChromaBrightness"); d.set(lowBatRedRgbEnabled, forKey: "LowBatRedRgb")
        d.set(Double(c.redComponent), forKey: "ChromaR"); d.set(Double(c.greenComponent), forKey: "ChromaG"); d.set(Double(c.blueComponent), forKey: "ChromaB")
        if !lastChargedTime.isEmpty { d.set(lastChargedTime, forKey: "LastChargedTime") }
        d.set(Array(customGames), forKey: "CustomGames"); d.set(Array(excludedApps), forKey: "ExcludedApps")
    }

    private func scheduleTimer() {
        refreshTimer?.invalidate()
        refreshTimer = Timer.scheduledTimer(withTimeInterval: TimeInterval(max(5, refreshSeconds)), repeats: true) { [weak self] _ in self?.triggerAsyncBackgroundPoll() }
    }

    @discardableResult private func addItem(_ m: NSMenu, _ title: String, _ action: Selector?, key: String = "", tag: Int = 0, on: Bool = false) -> NSMenuItem {
        let it = NSMenuItem(title: title, action: action, keyEquivalent: key)
        it.target = action == nil ? nil : self; it.tag = tag; it.state = on ? .on : .off; m.addItem(it); return it
    }

    private func addSubmenu(_ parent: NSMenu, _ title: String) -> NSMenu {
        let sub = NSMenu(), root = NSMenuItem(title: title, action: nil, keyEquivalent: "")
        parent.setSubmenu(sub, for: root); parent.addItem(root); return sub
    }

    private func buildMenuBar() {
        statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        if let base = NSImage(named: "AppIcon"), let icon = base.copy() as? NSImage {
            icon.size = NSSize(width: 18, height: 18); statusItem.button?.image = icon; statusItem.button?.imagePosition = .imageLeading; statusItem.button?.title = " --%"
        } else { statusItem.button?.title = "🖱 --%" }

        let menu = NSMenu()
        addItem(menu, "Open Control Center...", #selector(openDashboard), key: "o")
        menu.addItem(.separator())
        for info in [headerItem, batteryItem, lastChargedItem, detailsItem, gameStateItem] { info.isEnabled = false; menu.addItem(info) }
        menu.addItem(.separator())

        let pollMenu = addSubmenu(menu, "Polling Rate")
        let dispHz = MacSystemHelper.primaryDisplayRefreshRate()
        syncDisplayMenuItem = addItem(pollMenu, "Match Display Refresh (\(dispHz) Hz → \(MacSystemHelper.closestSupportedPollingRate(forDisplayHz: dispHz)) Hz)", #selector(toggleSyncDisplay))
        pollMenu.addItem(.separator())
        for hz in [125, 250, 500, 1000] { rateMenuItems[hz] = addItem(pollMenu, hz == 250 ? "250 Hz (4ms - Recommended)" : "\(hz) Hz (\(1000/hz)ms)", #selector(menuSetPoll(_:)), tag: hz) }

        let gameMenu = addSubmenu(menu, "Gaming Activity Boost (Auto 1000 Hz)")
        manualGameBoostMenuItem = addItem(gameMenu, "Manual Game Mode (Force 1000 Hz)", #selector(toggleManualGameBoost), on: manualGameBoostEnabled)
        gameBoostMenuItem = addItem(gameMenu, "Auto-Maximize to 1000 Hz When Any Game Launches", #selector(toggleGameBoost))
        notifyBoostOnMenuItem = addItem(gameMenu, "Notify When Game Boost Activates", #selector(toggleNotifyBoostOn), on: notifyGameBoostOn)
        notifyBoostOffMenuItem = addItem(gameMenu, "Notify When Game Boost Disables", #selector(toggleNotifyBoostOff), on: notifyGameBoostOff)

        let dpiMenu = addSubmenu(menu, "DPI Sensitivity")
        for d in [400, 800, 1200, 1600, 2400, 2600, 3200, 6400] { dpiMenuItems[d] = addItem(dpiMenu, "\(d) DPI", #selector(menuSetDpi(_:)), tag: d) }
        let idleMenu = addSubmenu(menu, "Sleep Timeout (Idle)")
        for m in [1, 2, 3, 5, 10, 15] { idleMenuItems[m * 60] = addItem(idleMenu, m == 1 ? "1 Minute" : "\(m) Minutes", #selector(menuSetIdle(_:)), tag: m * 60) }
        let lowMenu = addSubmenu(menu, "Low Battery Threshold")
        for p in [5, 10, 15, 20, 25, 30] { lowBatMenuItems[p] = addItem(lowMenu, "\(p)%", #selector(menuSetLowBat(_:)), tag: p) }
        let thumbMenu = addSubmenu(menu, "Thumb Side Buttons (Buttons 4 & 5)")
        let tiltMenu = addSubmenu(menu, "Wheel Tilt Buttons (Left & Right Tilt)")
        for (i, lbl) in RazerMacHid.buttonPairLabels.enumerated() {
            thumbMenuItems[i + 1] = addItem(thumbMenu, lbl, #selector(menuSetThumb(_:)), tag: i + 1)
            tiltMenuItems[i + 1] = addItem(tiltMenu, lbl, #selector(menuSetTilt(_:)), tag: i + 1)
        }

        menu.addItem(.separator())
        let settingsMenu = addSubmenu(menu, "Menu Bar Settings")
        let refMenu = addSubmenu(settingsMenu, "Battery Refresh Interval")
        for sec in [10, 30, 60, 300] { refreshMenuItems[sec] = addItem(refMenu, sec < 60 ? "\(sec) Seconds" : (sec == 60 ? "1 Minute" : "\(sec / 60) Minutes"), #selector(menuSetRefresh(_:)), tag: sec, on: sec == refreshSeconds) }
        autoStartMenuItem = addItem(settingsMenu, "Start Automatically at Login", #selector(toggleAutoStart))
        startMinMenuItem = addItem(settingsMenu, "Start Minimized (Menu Bar Only)", #selector(toggleStartMin))
        addItem(menu, "Refresh Status Now", #selector(onMenuRefreshNow), key: "r")
        menu.addItem(.separator())
        menu.addItem(NSMenuItem(title: "Quit", action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q"))
        statusItem.menu = menu
    }

    @objc func openDashboard() {
        if dashboardController == nil { forceRefreshSync(fullTelemetry: true); dashboardController = DashboardWindowController(app: self) }
        else { dashboardController?.refreshFromContext(forceReload: true) }
        NSApp.activate(ignoringOtherApps: true); dashboardController?.showWindow(nil); dashboardController?.window?.makeKeyAndOrderFront(nil)
    }

    func onDashboardClosed() { dashboardController = nil }
    func forceRefreshSync(fullTelemetry: Bool) { evaluateGameAndDisplay(app: NSWorkspace.shared.frontmostApplication, checkDisplay: true); applyPolledStatus(RazerMacHid.getStatus(fullTelemetry: fullTelemetry, previous: currentStatus)) }

    private func triggerAsyncBackgroundPoll() {
        guard !pollInFlight else { return }; pollInFlight = true
        let guiOpen = dashboardController?.window?.isVisible == true, prev = currentStatus
        DispatchQueue.global(qos: .utility).async {
            let st = RazerMacHid.getStatus(fullTelemetry: guiOpen, previous: prev)
            DispatchQueue.main.async { self.pollInFlight = false; self.applyPolledStatus(st) }
        }
    }

    @objc private func onActiveAppChanged(_ note: Notification) { evaluateGameAndDisplay(app: (note.userInfo?[NSWorkspace.applicationUserInfoKey] as? NSRunningApplication) ?? NSWorkspace.shared.frontmostApplication, checkDisplay: false) }
    @objc private func onScreenParamsChanged() { evaluateGameAndDisplay(app: NSWorkspace.shared.frontmostApplication, checkDisplay: true) }

    private func applyPollingRateAsync(_ hz: Int) {
        DispatchQueue.global(qos: .utility).async {
            if let v = RazerMacHid.setPollingRate(hz) { DispatchQueue.main.async { self.currentStatus?.pollingRateHz = v; self.applyPolledStatus(self.currentStatus) } }
        }
    }

    private func showGameBoostToast(activated: Bool, gameName: String?) {
        if (activated && !notifyGameBoostOn) || (!activated && !notifyGameBoostOff) { return }
        GameBoostToastBanner.show(title: activated ? "Game Boost ON • 1000 Hz" : "Game Boost OFF • \(desktopPollingRate) Hz", subtitle: activated ? "Active game: \(gameName ?? "Game")" : "Restored desktop polling rate", activated: activated)
    }

    private func evaluateGameAndDisplay(app: NSRunningApplication?, checkDisplay: Bool) {
        if checkDisplay && syncWithDisplay && !isGameBoostActive {
            let target = MacSystemHelper.closestSupportedPollingRate(forDisplayHz: MacSystemHelper.primaryDisplayRefreshRate())
            if target != desktopPollingRate { desktopPollingRate = target; applyPollingRateAsync(target) }
        }
        if manualGameBoostEnabled {
            if !isGameBoostActive { isGameBoostActive = true; activeGameName = "Manual"; applyPollingRateAsync(1000); showGameBoostToast(activated: true, gameName: "Manual Mode") }
            else { activeGameName = "Manual"; gameStateItem.title = "Game Mode: ACTIVE (Manual 1000 Hz)" }
            return
        }
        if !autoGameBoostEnabled {
            if isGameBoostActive { isGameBoostActive = false; activeGameName = nil; applyPollingRateAsync(desktopPollingRate); showGameBoostToast(activated: false, gameName: nil) }
            return
        }
        if let g = MacGameDetector.detectActiveGame(app: app, customGames: customGames, excludedApps: excludedApps) {
            if !isGameBoostActive { isGameBoostActive = true; activeGameName = g; applyPollingRateAsync(1000); showGameBoostToast(activated: true, gameName: g) }
            else { activeGameName = g; gameStateItem.title = "Game Boost: ACTIVE (1000 Hz - \(g))" }
        } else if isGameBoostActive {
            isGameBoostActive = false; activeGameName = nil; applyPollingRateAsync(desktopPollingRate); showGameBoostToast(activated: false, gameName: nil)
        }
    }

    func setCustomGames(_ games: Set<String>) { customGames = games; savePreferences(); evaluateGameAndDisplay(app: NSWorkspace.shared.frontmostApplication, checkDisplay: false) }
    func setExcludedApps(_ apps: Set<String>) { excludedApps = apps; savePreferences(); evaluateGameAndDisplay(app: NSWorkspace.shared.frontmostApplication, checkDisplay: false) }
    func setGameBoostNotifications(notifyOn: Bool, notifyOff: Bool) { notifyGameBoostOn = notifyOn; notifyGameBoostOff = notifyOff; notifyBoostOnMenuItem?.state = notifyOn ? .on : .off; notifyBoostOffMenuItem?.state = notifyOff ? .on : .off; savePreferences() }
    func setDesktopPollingRate(_ hz: Int, refresh: Bool = true) { syncWithDisplay = false; desktopPollingRate = hz; savePreferences(); if !isGameBoostActive { applyPollingRateAsync(hz) } else if refresh { applyPolledStatus(currentStatus) } }
    func setSyncWithDisplay(_ enabled: Bool, refresh: Bool = true) { syncWithDisplay = enabled; if enabled { desktopPollingRate = MacSystemHelper.closestSupportedPollingRate(forDisplayHz: MacSystemHelper.primaryDisplayRefreshRate()); savePreferences(); if !isGameBoostActive { applyPollingRateAsync(desktopPollingRate) } } else { savePreferences() }; if refresh { applyPolledStatus(currentStatus) } }
    func setManualGameBoost(_ enabled: Bool) { manualGameBoostEnabled = enabled; manualGameBoostMenuItem?.state = enabled ? .on : .off; savePreferences(); evaluateGameAndDisplay(app: NSWorkspace.shared.frontmostApplication, checkDisplay: false); applyPolledStatus(currentStatus) }
    func setGameBoost(_ enabled: Bool, refresh: Bool = true) { autoGameBoostEnabled = enabled; savePreferences(); evaluateGameAndDisplay(app: NSWorkspace.shared.frontmostApplication, checkDisplay: false); if refresh { applyPolledStatus(currentStatus) } }
    func setPreferredChroma(effect: Int, color: NSColor, brightness: Int) { preferredChromaEffect = effect; preferredChromaColor = color; preferredChromaBrightness = max(0, min(100, brightness)); isLowBatteryRgbActive = false; savePreferences() }
    func setAutoStart(_ enabled: Bool) { LaunchAtLoginManager.setEnabled(enabled, startMinimized: startMinimized); autoStartMenuItem.state = LaunchAtLoginManager.isEnabled ? .on : .off }
    func setStartMinimized(_ enabled: Bool) { startMinimized = enabled; startMinMenuItem.state = enabled ? .on : .off; savePreferences(); if LaunchAtLoginManager.isEnabled { LaunchAtLoginManager.setEnabled(true, startMinimized: enabled) } }
    func setRefreshInterval(_ sec: Int) { refreshSeconds = sec; for (k, it) in refreshMenuItems { it.state = (k == sec) ? .on : .off }; savePreferences(); scheduleTimer() }

    func setLowBatRedRgb(_ enabled: Bool) {
        lowBatRedRgbEnabled = enabled
        if !enabled && isLowBatteryRgbActive {
            isLowBatteryRgbActive = false
            let eff = preferredChromaEffect, col = preferredChromaColor, b = UInt8((Double(preferredChromaBrightness) * 2.55).rounded())
            DispatchQueue.global(qos: .utility).async { _ = RazerMacHid.setChromaLighting(mode: eff, color: col, brightness: b) }
        }
        savePreferences()
    }

    private func runMenuHid(_ work: @escaping () -> Bool, onSuccess: @escaping () -> Void) {
        DispatchQueue.global(qos: .utility).async { if work() { DispatchQueue.main.async { onSuccess() } } }
    }

    @objc private func toggleSyncDisplay() { setSyncWithDisplay(!syncWithDisplay) }
    @objc private func toggleManualGameBoost() { setManualGameBoost(!manualGameBoostEnabled) }
    @objc private func toggleGameBoost() { setGameBoost(!autoGameBoostEnabled) }
    @objc private func toggleNotifyBoostOn() { setGameBoostNotifications(notifyOn: !notifyGameBoostOn, notifyOff: notifyGameBoostOff) }
    @objc private func toggleNotifyBoostOff() { setGameBoostNotifications(notifyOn: notifyGameBoostOn, notifyOff: !notifyGameBoostOff) }
    @objc private func toggleAutoStart() { setAutoStart(!LaunchAtLoginManager.isEnabled) }
    @objc private func toggleStartMin() { setStartMinimized(!startMinimized) }
    @objc private func onMenuRefreshNow() { triggerAsyncBackgroundPoll() }
    @objc private func menuSetPoll(_ s: NSMenuItem) { setDesktopPollingRate(s.tag) }
    @objc private func menuSetRefresh(_ s: NSMenuItem) { setRefreshInterval(s.tag) }
    @objc private func menuSetDpi(_ s: NSMenuItem) { let d = s.tag; runMenuHid({ RazerMacHid.setDpi(d) }) { self.triggerAsyncBackgroundPoll() } }
    @objc private func menuSetIdle(_ s: NSMenuItem) { let v = s.tag; runMenuHid({ RazerMacHid.setIdleTime(seconds: v) }) { self.currentStatus?.idleTimeSeconds = v; self.applyPolledStatus(self.currentStatus) } }
    @objc private func menuSetLowBat(_ s: NSMenuItem) { let v = s.tag; runMenuHid({ RazerMacHid.setLowBatteryThreshold(percent: v) }) { self.currentStatus?.lowBatteryThresholdPercent = v; self.applyPolledStatus(self.currentStatus) } }
    @objc private func menuSetThumb(_ s: NSMenuItem) { let m = s.tag, rev = currentStatus?.thumbButtonsReversed ?? false; runMenuHid({ RazerMacHid.setButtonPairMode(isThumbSidePair: true, mode: m, reversed: rev) }) { self.currentStatus?.thumbButtonsMode = m; self.applyPolledStatus(self.currentStatus) } }
    @objc private func menuSetTilt(_ s: NSMenuItem) { let m = s.tag, rev = currentStatus?.tiltWheelReversed ?? false; runMenuHid({ RazerMacHid.setButtonPairMode(isThumbSidePair: false, mode: m, reversed: rev) }) { self.currentStatus?.tiltWheelMode = m; self.applyPolledStatus(self.currentStatus) } }

    func applyPolledStatus(_ incoming: RazerDeviceStatus?) {
        let prevPid = currentStatus?.productId ?? 0
        syncDisplayMenuItem.state = syncWithDisplay ? .on : .off; manualGameBoostMenuItem?.state = manualGameBoostEnabled ? .on : .off; gameBoostMenuItem.state = autoGameBoostEnabled ? .on : .off
        autoStartMenuItem.state = LaunchAtLoginManager.isEnabled ? .on : .off; startMinMenuItem.state = startMinimized ? .on : .off
        gameStateItem.title = manualGameBoostEnabled ? "Game Mode: ACTIVE (Manual 1000 Hz)"
            : !autoGameBoostEnabled ? "Game Mode: Auto Off (Standby)"
            : (isGameBoostActive && activeGameName != nil) ? "Game Mode: ACTIVE (Auto - \(activeGameName!))"
            : "Game Mode: Standby (Desktop \(desktopPollingRate) Hz -> Game 1000 Hz)"

        guard var dev = incoming else {
            currentStatus = nil
            statusItem.button?.title = statusItem.button?.image != nil ? " --" : "🖱 --"
            headerItem.title = "Razer Pro Click V2 (Disconnected)"; batteryItem.title = "Battery: --"; detailsItem.title = "Connect receiver, USB-C, or Bluetooth"
            dashboardController?.refreshFromContext(forceReload: false); return
        }
        if !dev.isBluetooth, prevPid != 0, dev.productId != prevPid { applyPollingRateAsync(isGameBoostActive ? 1000 : desktopPollingRate) }

        if dev.isAwake && dev.batteryRaw > 0 {
            if !dev.isCharging && lastValidBattery > 0 && dev.batteryPercent > lastValidBattery && (dev.batteryPercent - lastValidBattery) <= 1 { dev.batteryPercent = lastValidBattery }
            else { lastValidBattery = dev.batteryPercent }
        }
        currentStatus = dev
        let shownPct = (dev.isAwake || lastValidBattery < 0) ? dev.batteryPercent : lastValidBattery

        if dev.isAwake && dev.isCharging && Date().timeIntervalSince(lastChargedWriteDate) >= 60 {
            let now = Date(); lastChargedTime = Self.dateFmt.string(from: now); lastChargedWriteDate = now; savePreferences()
        }
        if lowBatRedRgbEnabled && !dev.isBluetooth && dev.isAwake && dev.batteryRaw > 0 && dev.lowBatteryThresholdPercent > 0 {
            if !dev.isCharging && shownPct <= dev.lowBatteryThresholdPercent {
                if !isLowBatteryRgbActive { isLowBatteryRgbActive = true; DispatchQueue.global(qos: .utility).async { _ = RazerMacHid.setChromaLighting(mode: 3, color: .red, brightness: 255) } }
            } else if isLowBatteryRgbActive {
                isLowBatteryRgbActive = false; let eff = preferredChromaEffect, col = preferredChromaColor, b = UInt8((Double(preferredChromaBrightness) * 2.55).rounded())
                DispatchQueue.global(qos: .utility).async { _ = RazerMacHid.setChromaLighting(mode: eff, color: col, brightness: b) }
            }
        }

        let batStr = dev.isBluetooth ? "\(shownPct)% (Bluetooth LE)"
            : (!dev.isAwake && dev.batteryRaw == 0) ? (lastValidBattery > 0 ? "\(lastValidBattery)% (Sleeping)" : "Sleeping")
            : "\(shownPct)% (\(dev.isCharging ? "Charging" : "Discharging"), raw \(dev.batteryRaw)/255)"
        headerItem.title = "\(dev.deviceName) [\(dev.connectionMode)]"
        batteryItem.title = "Battery: \(batStr)  (FW \(dev.firmwareVersion))"
        lastChargedItem.title = "Last Charged: \(lastChargedTime.isEmpty ? "--" : lastChargedTime)"
        detailsItem.title = "Poll: \(dev.pollingRateHz) Hz | \(dev.dpiX) DPI | Sleep: \(Int((Double(dev.idleTimeSeconds) / 60.0).rounded()))m"

        let prefix = statusItem.button?.image != nil ? " " : "🖱 "
        statusItem.button?.title = (!dev.isAwake && lastValidBattery < 0) ? "\(prefix)Zz" : "\(prefix)\(shownPct)%\(dev.isCharging ? "⚡" : "")\(isGameBoostActive ? "🔥" : "")"

        for (map, val) in [(rateMenuItems, dev.pollingRateHz), (dpiMenuItems, dev.dpiX), (idleMenuItems, dev.idleTimeSeconds), (lowBatMenuItems, dev.lowBatteryThresholdPercent), (thumbMenuItems, dev.thumbButtonsMode), (tiltMenuItems, dev.tiltWheelMode)] {
            for (k, it) in map { it.state = (k == val) ? .on : .off }
        }
        dashboardController?.refreshFromContext(forceReload: false)
    }
}

let app = NSApplication.shared
app.setActivationPolicy(.accessory)
let delegate = AppDelegate()
app.delegate = delegate
app.run()
