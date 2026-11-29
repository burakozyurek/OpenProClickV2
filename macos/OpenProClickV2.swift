import Foundation
import Cocoa
import CoreGraphics
import UniformTypeIdentifiers

// MARK: - Razer Device Telemetry Model

final class RazerDeviceStatus {
    var deviceName: String = "Razer Pro Click V2"
    var connectionMode: String = "2.4GHz Wireless"
    var productId: Int = 0x00D1
    var batteryRaw: Int = 0
    var batteryPercent: Int = 0
    var batteryMillivolts: Int = 0
    var isCharging: Bool = false
    var pollingRateHz: Int = 250
    var pollingRateCode: UInt8 = 0x04
    var dpiX: Int = 1600
    var dpiY: Int = 1600
    var activeDpiStage: Int = 3
    var dpiStages: [Int] = [400, 800, 1600, 3200, 6400]
    var dpiStageCount: Int = 5
    var idleTimeSeconds: Int = 60
    var lowBatteryThresholdPercent: Int = 15
    var firmwareVersion: String = "v1.00"
    var isAwake: Bool = false
    var isBluetooth: Bool = false
    var thumbButtonsMode: Int = 3
    var thumbButtonsReversed: Bool = false
    var tiltWheelMode: Int = 1
    var tiltWheelReversed: Bool = false

    func clone() -> RazerDeviceStatus {
        let c = RazerDeviceStatus()
        c.deviceName = deviceName
        c.connectionMode = connectionMode
        c.productId = productId
        c.batteryRaw = batteryRaw
        c.batteryPercent = batteryPercent
        c.batteryMillivolts = batteryMillivolts
        c.isCharging = isCharging
        c.pollingRateHz = pollingRateHz
        c.pollingRateCode = pollingRateCode
        c.dpiX = dpiX
        c.dpiY = dpiY
        c.activeDpiStage = activeDpiStage
        c.dpiStages = dpiStages
        c.dpiStageCount = dpiStageCount
        c.idleTimeSeconds = idleTimeSeconds
        c.lowBatteryThresholdPercent = lowBatteryThresholdPercent
        c.firmwareVersion = firmwareVersion
        c.isAwake = isAwake
        c.isBluetooth = isBluetooth
        c.thumbButtonsMode = thumbButtonsMode
        c.thumbButtonsReversed = thumbButtonsReversed
        c.tiltWheelMode = tiltWheelMode
        c.tiltWheelReversed = tiltWheelReversed
        return c
    }
}

// MARK: - Display Refresh & Event-Driven Game Detector (0% Idle CPU)

enum MacSystemHelper {
    static func primaryDisplayRefreshRate() -> Int {
        if let mode = CGDisplayCopyDisplayMode(CGMainDisplayID()) {
            let rate = Int(mode.refreshRate.rounded())
            if rate > 0 {
                return rate
            }
        }
        if let screen = NSScreen.main {
            let maxFps = screen.maximumFramesPerSecond
            if maxFps > 0 {
                return maxFps
            }
        }
        return 60
    }

    static func closestSupportedPollingRate(forDisplayHz displayHz: Int) -> Int {
        for std in [125, 250, 500, 1000] {
            if std >= displayHz {
                return std
            }
        }
        return 1000
    }
}

enum MacGameDetector {
    private static let excludedBundleIds: Set<String> = [
        "com.apple.finder", "com.apple.Safari", "com.apple.Terminal", "com.apple.dt.Xcode",
        "com.apple.systempreferences", "com.apple.ActivityMonitor", "com.apple.Music",
        "com.apple.TV", "com.apple.mail", "com.apple.iCal", "com.apple.Notes",
        "com.apple.Photos", "com.apple.Preview", "com.apple.QuickTimePlayerX", "com.apple.ScreenSharing",
        "com.google.Chrome", "org.mozilla.firefox", "company.thebrowser.Browser",
        "com.brave.Browser", "com.microsoft.edgemac", "com.operasoftware.Opera",
        "com.microsoft.VSCode", "com.todesktop.230313mzl4w4u92", "com.hnc.Discord",
        "com.tinyspeck.slackmacgap", "com.spotify.client", "org.videolan.vlc",
        "com.colliderli.iina", "io.mpv", "tv.plex.player.macos", "org.jellyfin.player",
        "com.adobe.Photoshop", "com.adobe.LightroomClassicCC7", "com.adobe.illustrator",
        "com.figma.Desktop", "com.canva.CanvaDesktop", "pl.maketheweb.cleanshotx",
        "com.sindresorhus.Plash", "com.aerialscreensaver.app",
        "com.valvesoftware.steam", "com.valvesoftware.steam.helper",
        "com.epicgames.EpicGamesLauncher", "com.gog.galaxy",
        "com.burakozyurek.openproclickv2"
    ]

    private static let excludedNames: Set<String> = [
        "finder", "safari", "chrome", "google chrome", "firefox", "arc", "brave browser",
        "microsoft edge", "code", "cursor", "xcode", "terminal", "iterm2", "warp",
        "photos", "preview", "quicktime player", "iina", "mpv", "vlc", "plex", "jellyfin media player",
        "wallpaper engine", "plash", "aerial", "iwallpaper", "dynamic wallpaper", "backdrop",
        "photoshop", "adobe photoshop", "lightroom", "illustrator", "blender", "aseprite", "krita", "gimp",
        "figma", "canva", "cleanshot x", "discord", "slack", "spotify",
        "steam", "epic games launcher", "gog galaxy", "battle.net", "openproclickv2", "obs"
    ]

    private static let excludedPathMarkers: [String] = [
        "/wallpaper_engine/",
        "/lossless scaling/",
        "/sharex/",
        "/aseprite/",
        "/blender",
        "/obs.app",
        "/adobe "
    ]

    private static let gamePathIndicators: [String] = [
        "/steamapps/common/",
        "/epic games/",
        "/gog.com/",
        "/crossover",
        "/whisky/",
        "/heroic/",
        "/mythic/",
        "/gameportingtoolkit",
        "/games/"
    ]

    static func detectActiveGame(app: NSRunningApplication?, customGames: Set<String>, excludedApps: Set<String>) -> String? {
        guard let app = app, !app.isTerminated else { return nil }

        let name = app.localizedName ?? app.bundleURL?.deletingPathExtension().lastPathComponent ?? ""
        let exeName = app.executableURL?.lastPathComponent ?? ""
        let bundleId = app.bundleIdentifier ?? ""

        for ex in excludedApps {
            if ex.caseInsensitiveCompare(name) == .orderedSame ||
               ex.caseInsensitiveCompare(exeName) == .orderedSame ||
               (!bundleId.isEmpty && ex.caseInsensitiveCompare(bundleId) == .orderedSame) {
                return nil
            }
        }

        for custom in customGames {
            if custom.caseInsensitiveCompare(name) == .orderedSame ||
               custom.caseInsensitiveCompare(exeName) == .orderedSame ||
               (!bundleId.isEmpty && custom.caseInsensitiveCompare(bundleId) == .orderedSame) {
                return name.isEmpty ? custom : name
            }
        }

        if !bundleId.isEmpty && excludedBundleIds.contains(bundleId) {
            return nil
        }
        if excludedNames.contains(name.lowercased()) || excludedNames.contains(exeName.lowercased()) {
            return nil
        }

        if let bundleUrl = app.bundleURL {
            let lowerPath = bundleUrl.path.lowercased()
            if lowerPath.hasPrefix("/system/") || lowerPath.hasPrefix("/library/core") {
                return nil
            }
            for exPath in excludedPathMarkers where lowerPath.contains(exPath) {
                return nil
            }

            // 1. Native macOS / App Store / Steam / Epic games declare public.app-category.games
            if let bundle = Bundle(url: bundleUrl),
               let category = bundle.object(forInfoDictionaryKey: "LSApplicationCategoryType") as? String,
               category.lowercased().contains("public.app-category.games") {
                return name.isEmpty ? bundleUrl.deletingPathExtension().lastPathComponent : name
            }

            // 2. Known game library folders & Wine / GPTK / CrossOver game containers
            for marker in gamePathIndicators {
                if lowerPath.contains(marker) {
                    return name.isEmpty ? bundleUrl.deletingPathExtension().lastPathComponent : name
                }
            }

            // 3. Unity / Unreal / Steamworks frameworks inside bundle
            let fwDir = bundleUrl.appendingPathComponent("Contents/Frameworks")
            let engineMarkers = [
                "UnityPlayer.dylib",
                "libsteam_api.dylib",
                "EOSSDK-Mac-Shipping.dylib"
            ]
            for em in engineMarkers {
                if FileManager.default.fileExists(atPath: fwDir.appendingPathComponent(em).path) {
                    return name.isEmpty ? bundleUrl.deletingPathExtension().lastPathComponent : name
                }
            }
        }

        if let exePath = app.executableURL?.path.lowercased() {
            for exPath in excludedPathMarkers where exePath.contains(exPath) {
                return nil
            }
            if exePath.contains("wine64-preloader") || exePath.contains("wine-preloader") || exePath.contains("-mac-shipping") {
                return name.isEmpty ? "Wine / Native Game" : name
            }
            for marker in gamePathIndicators where exePath.contains(marker) {
                return name.isEmpty ? exeName : name
            }
        }

        return nil
    }
}

// MARK: - Razer 90-Byte USB / HID + Bluetooth LE Controller

final class RazerMacHid {
    static let txId: UInt8 = 0x1F
    static let supportedPids: [Int: (String, String)] = [
        0x00D0: ("Razer Pro Click V2", "Wired USB-C"),
        0x00D1: ("Razer Pro Click V2", "2.4GHz Wireless"),
        0x00C7: ("Razer Pro Click V2 Vertical", "Wired USB-C"),
        0x00C8: ("Razer Pro Click V2 Vertical", "2.4GHz Wireless")
    ]

    static let buttonPairLabels: [String] = [
        "Horizontal: Scroll Left / Right",
        "Vertical: Scroll Down / Up",
        "Browser: Back / Forward (Default)",
        "Keyboard: Page Up / Page Down",
        "Keyboard: Home / End",
        "Keyboard: Arrow Up / Arrow Down",
        "Keyboard: Arrow Left / Arrow Right",
        "Media: Volume Down / Volume Up",
        "Media: Previous / Next Track",
        "Browser: Zoom Out / Zoom In (Cmd - / +)",
        "Browser: Zoom Out / Zoom In (Ctrl - / +)"
    ]

    private static let lock = NSLock()

    private static func buildReport(cmdClass: UInt8, cmdId: UInt8, dataSize: UInt8, args: [UInt8] = []) -> [UInt8] {
        var buf = [UInt8](repeating: 0, count: 90)
        buf[0] = 0x00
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

    private static func transactLocked(cmdClass: UInt8, cmdId: UInt8, dataSize: UInt8, args: [UInt8] = [], maxRetries: Int = 4) -> (resp: [UInt8]?, pid: Int, state: Int32) {
        let req = buildReport(cmdClass: cmdClass, cmdId: cmdId, dataSize: dataSize, args: args)
        var resp = [UInt8](repeating: 0, count: 90)
        var pid: UInt16 = 0
        let rc = req.withUnsafeBufferPointer { reqPtr -> Int32 in
            resp.withUnsafeMutableBufferPointer { respPtr -> Int32 in
                razer_mac_transact(&pid, reqPtr.baseAddress, respPtr.baseAddress, Int32(maxRetries))
            }
        }
        if rc == 1 {
            return (resp, Int(pid), 1)
        }
        return (nil, Int(pid), rc)
    }

    static func decodePollingRate(_ code: UInt8) -> Int {
        switch code {
        case 0x01: return 1000
        case 0x02: return 500
        case 0x04: return 250
        case 0x08: return 125
        default:   return 0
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

    @discardableResult
    static func setPollingRate(_ hz: Int) -> Int? {
        lock.lock()
        defer { lock.unlock() }
        let code = encodePollingRate(hz)
        let setRes = transactLocked(cmdClass: 0x00, cmdId: 0x05, dataSize: 0x01, args: [code])
        guard setRes.state == 1 else { return nil }
        let getRes = transactLocked(cmdClass: 0x00, cmdId: 0x85, dataSize: 0x01)
        if let r = getRes.resp {
            return decodePollingRate(r[8])
        }
        return hz
    }

    @discardableResult
    static func setDpi(_ dpi: Int) -> Bool {
        lock.lock()
        defer { lock.unlock() }
        let clamped = max(100, min(30000, dpi))
        let hi = UInt8((clamped >> 8) & 0xFF)
        let lo = UInt8(clamped & 0xFF)
        return transactLocked(cmdClass: 0x04, cmdId: 0x05, dataSize: 0x07, args: [0x01, hi, lo, hi, lo, 0x00, 0x00]).state == 1
    }

    @discardableResult
    static func setDpiStages(activeStageOneBased: Int, stages: [Int]) -> Bool {
        guard !stages.isEmpty && stages.count <= 5 else { return false }
        lock.lock()
        defer { lock.unlock() }

        let count = stages.count
        let active = max(1, min(count, activeStageOneBased))
        var args = [UInt8](repeating: 0, count: 0x26)
        args[0] = 0x01
        args[1] = UInt8(active)
        args[2] = UInt8(count)

        for i in 0..<count {
            let val = max(100, min(30000, stages[i]))
            let off = 3 + i * 7
            args[off] = UInt8(i + 1)
            args[off + 1] = UInt8((val >> 8) & 0xFF)
            args[off + 2] = UInt8(val & 0xFF)
            args[off + 3] = UInt8((val >> 8) & 0xFF)
            args[off + 4] = UInt8(val & 0xFF)
        }

        let ok = transactLocked(cmdClass: 0x04, cmdId: 0x06, dataSize: 0x26, args: args).state == 1
        let activeDpi = max(100, min(30000, stages[active - 1]))
        let hi = UInt8((activeDpi >> 8) & 0xFF)
        let lo = UInt8(activeDpi & 0xFF)
        _ = transactLocked(cmdClass: 0x04, cmdId: 0x05, dataSize: 0x07, args: [0x01, hi, lo, hi, lo, 0x00, 0x00])
        return ok
    }

    @discardableResult
    static func setIdleTime(seconds: Int) -> Bool {
        lock.lock()
        defer { lock.unlock() }
        let s = max(60, min(900, seconds))
        return transactLocked(cmdClass: 0x07, cmdId: 0x03, dataSize: 0x02, args: [UInt8((s >> 8) & 0xFF), UInt8(s & 0xFF)]).state == 1
    }

    @discardableResult
    static func setLowBatteryThreshold(percent: Int) -> Bool {
        lock.lock()
        defer { lock.unlock() }
        let p = max(5, min(30, percent))
        let raw = UInt8((Double(p) / 100.0 * 255.0).rounded())
        return transactLocked(cmdClass: 0x07, cmdId: 0x01, dataSize: 0x01, args: [raw]).state == 1
    }

    @discardableResult
    static func setChromaLighting(mode: Int, color: NSColor, brightness: UInt8) -> Bool {
        lock.lock()
        defer { lock.unlock() }

        let srgb = color.usingColorSpace(.sRGB) ?? color
        let r = UInt8(max(0, min(255, Int((srgb.redComponent * 255.0).rounded()))))
        let g = UInt8(max(0, min(255, Int((srgb.greenComponent * 255.0).rounded()))))
        let b = UInt8(max(0, min(255, Int((srgb.blueComponent * 255.0).rounded()))))

        _ = transactLocked(cmdClass: 0x0F, cmdId: 0x04, dataSize: 0x03, args: [0x01, 0x00, brightness])

        let size: UInt8
        let args: [UInt8]
        switch mode {
        case 0: // Off
            size = 0x06
            args = [0x01, 0x00, 0x00, 0x00, 0x00, 0x00]
        case 1: // Spectrum Cycling
            size = 0x06
            args = [0x01, 0x00, 0x03, 0x00, 0x00, 0x00]
        case 2: // Wave
            size = 0x06
            args = [0x01, 0x00, 0x04, 0x01, 0x28, 0x00]
        case 3: // Static Color
            size = 0x09
            args = [0x01, 0x00, 0x01, 0x00, 0x00, 0x01, r, g, b]
        default: // Breathing Color
            size = 0x09
            args = [0x01, 0x00, 0x02, 0x01, 0x00, 0x01, r, g, b]
        }

        return transactLocked(cmdClass: 0x0F, cmdId: 0x02, dataSize: size, args: args).state == 1
    }

    private static func buttonPairPayloads(mode: Int, reversed: Bool) -> ([UInt8], [UInt8]) {
        var a: [UInt8]
        var b: [UInt8]
        switch mode {
        case 1: // Horizontal Scroll Left / Right (0x68 / 0x69)
            a = [0x0E, 0x03, 0x68, 0x00, 0x14]
            b = [0x0E, 0x03, 0x69, 0x00, 0x14]
        case 2: // Vertical Scroll Down / Up (0x0A / 0x09)
            a = [0x01, 0x01, 0x0A, 0x00, 0x00]
            b = [0x01, 0x01, 0x09, 0x00, 0x00]
        case 3: // Browser Back / Forward (0x04 / 0x05)
            a = [0x01, 0x01, 0x04, 0x00, 0x00]
            b = [0x01, 0x01, 0x05, 0x00, 0x00]
        case 4: // Page Up / Page Down
            a = [0x02, 0x02, 0x00, 0x4B, 0x00]
            b = [0x02, 0x02, 0x00, 0x4E, 0x00]
        case 5: // Home / End
            a = [0x02, 0x02, 0x00, 0x4A, 0x00]
            b = [0x02, 0x02, 0x00, 0x4D, 0x00]
        case 6: // Arrow Up / Arrow Down
            a = [0x02, 0x02, 0x00, 0x52, 0x00]
            b = [0x02, 0x02, 0x00, 0x51, 0x00]
        case 7: // Arrow Left / Arrow Right
            a = [0x02, 0x02, 0x00, 0x50, 0x00]
            b = [0x02, 0x02, 0x00, 0x4F, 0x00]
        case 8: // Volume Down / Volume Up
            a = [0x0A, 0x02, 0x00, 0xEA, 0x00]
            b = [0x0A, 0x02, 0x00, 0xE9, 0x00]
        case 9: // Previous / Next Track
            a = [0x0A, 0x02, 0x00, 0xB6, 0x00]
            b = [0x0A, 0x02, 0x00, 0xB5, 0x00]
        case 10: // macOS Browser Zoom Out / In (Cmd + Numpad - / +)
            a = [0x02, 0x02, 0x08, 0x56, 0x00]
            b = [0x02, 0x02, 0x08, 0x57, 0x00]
        case 11: // Cross-Platform Browser Zoom Out / In (Ctrl + Numpad - / +)
            a = [0x02, 0x02, 0x01, 0x56, 0x00]
            b = [0x02, 0x02, 0x01, 0x57, 0x00]
        default:
            a = [0x01, 0x01, 0x04, 0x00, 0x00]
            b = [0x01, 0x01, 0x05, 0x00, 0x00]
        }
        if reversed {
            swap(&a, &b)
        }
        return (a, b)
    }

    private static func decodeButtonPairMode(catA: UInt8, b2A: UInt8, b3A: UInt8, catB: UInt8, b2B: UInt8, b3B: UInt8) -> (mode: Int, reversed: Bool) {
        if (catA == 0x0E || catA == 0x01) && (catB == 0x0E || catB == 0x01) {
            if b2A == 0x68 && b2B == 0x69 { return (1, false) }
            if b2A == 0x69 && b2B == 0x68 { return (1, true) }
            if b2A == 0x0A && b2B == 0x09 { return (2, false) }
            if b2A == 0x09 && b2B == 0x0A { return (2, true) }
            if b2A == 0x04 && b2B == 0x05 { return (3, false) }
            if b2A == 0x05 && b2B == 0x04 { return (3, true) }
        }
        if catA == 0x02 && catB == 0x02 {
            if b2A == 0x00 && b2B == 0x00 {
                if b3A == 0x4B && b3B == 0x4E { return (4, false) }
                if b3A == 0x4E && b3B == 0x4B { return (4, true) }
                if b3A == 0x4A && b3B == 0x4D { return (5, false) }
                if b3A == 0x4D && b3B == 0x4A { return (5, true) }
                if b3A == 0x52 && b3B == 0x51 { return (6, false) }
                if b3A == 0x51 && b3B == 0x52 { return (6, true) }
                if b3A == 0x50 && b3B == 0x4F { return (7, false) }
                if b3A == 0x4F && b3B == 0x50 { return (7, true) }
            }
            if b2A == 0x08 && b2B == 0x08 {
                if (b3A == 0x56 || b3A == 0x2D) && (b3B == 0x57 || b3B == 0x2E) { return (10, false) }
                if (b3A == 0x57 || b3A == 0x2E) && (b3B == 0x56 || b3B == 0x2D) { return (10, true) }
            }
            if b2A == 0x01 && b2B == 0x01 {
                if (b3A == 0x56 || b3A == 0x2D) && (b3B == 0x57 || b3B == 0x2E) { return (11, false) }
                if (b3A == 0x57 || b3A == 0x2E) && (b3B == 0x56 || b3B == 0x2D) { return (11, true) }
            }
        }
        if catA == 0x0A && catB == 0x0A && b2A == 0x00 && b2B == 0x00 {
            if b3A == 0xEA && b3B == 0xE9 { return (8, false) }
            if b3A == 0xE9 && b3B == 0xEA { return (8, true) }
            if b3A == 0xB6 && b3B == 0xB5 { return (9, false) }
            if b3A == 0xB5 && b3B == 0xB6 { return (9, true) }
        }
        return (0, false)
    }

    @discardableResult
    static func setButtonPairMode(isThumbSidePair: Bool, mode: Int, reversed: Bool) -> Bool {
        lock.lock()
        defer { lock.unlock() }

        let btnA: UInt8 = isThumbSidePair ? 0x04 : 0x34
        let btnB: UInt8 = isThumbSidePair ? 0x05 : 0x35
        let (actA, actB) = buttonPairPayloads(mode: mode, reversed: reversed)

        var ok = true
        for prof: UInt8 in [0x01, 0x00] {
            for layer: UInt8 in [0x00, 0x01] {
                let r1 = transactLocked(cmdClass: 0x02, cmdId: 0x0C, dataSize: 0x0A, args: [prof, btnA, layer] + actA + [0, 0])
                let r2 = transactLocked(cmdClass: 0x02, cmdId: 0x0C, dataSize: 0x0A, args: [prof, btnB, layer] + actB + [0, 0])
                if prof == 0x01 && layer == 0x00 {
                    ok = (r1.state == 1 && r2.state == 1)
                }
            }
        }
        return ok
    }

    private static func tryBluetoothStatus(previous: RazerDeviceStatus?) -> RazerDeviceStatus? {
        var blePct: Int32 = -1
        var isVert: Int32 = 0
        guard razer_mac_query_ble_status(&blePct, &isVert) == 1 else {
            return nil
        }

        let st = RazerDeviceStatus()
        st.deviceName = isVert != 0 ? "Razer Pro Click V2 Vertical" : "Razer Pro Click V2"
        st.connectionMode = "Bluetooth LE"
        st.productId = 0xB71E
        let pct = blePct >= 0 ? Int(blePct) : (previous?.batteryPercent ?? 0)
        st.batteryPercent = pct
        st.batteryRaw = Int((Double(pct) / 100.0 * 255.0).rounded())
        st.isCharging = false
        st.pollingRateHz = 125
        st.pollingRateCode = 0x08
        st.dpiX = previous?.dpiX ?? 1600
        st.dpiY = previous?.dpiY ?? 1600
        st.activeDpiStage = previous?.activeDpiStage ?? 3
        st.dpiStages = previous?.dpiStages ?? [400, 800, 1600, 3200, 6400]
        st.dpiStageCount = previous?.dpiStageCount ?? 5
        st.idleTimeSeconds = previous?.idleTimeSeconds ?? 60
        st.lowBatteryThresholdPercent = previous?.lowBatteryThresholdPercent ?? 15
        st.firmwareVersion = previous?.firmwareVersion ?? "BLE"
        st.isAwake = true
        st.isBluetooth = true
        st.thumbButtonsMode = previous?.thumbButtonsMode ?? 3
        st.thumbButtonsReversed = previous?.thumbButtonsReversed ?? false
        st.tiltWheelMode = previous?.tiltWheelMode ?? 1
        st.tiltWheelReversed = previous?.tiltWheelReversed ?? false
        return st
    }

    static func getStatus(fullTelemetry: Bool, previous: RazerDeviceStatus?) -> RazerDeviceStatus? {
        lock.lock()
        defer { lock.unlock() }

        let usbPid = Int(razer_mac_find_usb_pid())
        if usbPid == 0 {
            return tryBluetoothStatus(previous: previous)
        }

        let batRes = transactLocked(cmdClass: 0x07, cmdId: 0x80, dataSize: 0x02)
        let resolvedPid = batRes.pid != 0 ? batRes.pid : usbPid
        guard let info = supportedPids[resolvedPid] else {
            return tryBluetoothStatus(previous: previous)
        }

        let st = RazerDeviceStatus()
        st.deviceName = info.0
        st.connectionMode = info.1
        st.productId = resolvedPid

        if let prev = previous, prev.productId == resolvedPid {
            st.pollingRateHz = prev.pollingRateHz
            st.pollingRateCode = prev.pollingRateCode
            st.dpiX = prev.dpiX
            st.dpiY = prev.dpiY
            st.activeDpiStage = prev.activeDpiStage
            st.dpiStageCount = prev.dpiStageCount
            st.dpiStages = prev.dpiStages
            st.idleTimeSeconds = prev.idleTimeSeconds
            st.lowBatteryThresholdPercent = prev.lowBatteryThresholdPercent
            st.firmwareVersion = prev.firmwareVersion
            st.thumbButtonsMode = prev.thumbButtonsMode
            st.thumbButtonsReversed = prev.thumbButtonsReversed
            st.tiltWheelMode = prev.tiltWheelMode
            st.tiltWheelReversed = prev.tiltWheelReversed
            st.batteryMillivolts = prev.batteryMillivolts
        }

        if let bat = batRes.resp {
            st.batteryRaw = Int(bat[9])
            st.batteryPercent = Int((Double(st.batteryRaw) / 255.0 * 100.0).rounded())
            st.isAwake = st.batteryRaw > 0 || resolvedPid == 0x00D0 || resolvedPid == 0x00C7
        }

        if !st.isAwake {
            // If wireless dongle is idle because mouse switched to Bluetooth LE, show live BLE status!
            if let ble = tryBluetoothStatus(previous: previous) {
                return ble
            }
            return st
        }

        if let chg = transactLocked(cmdClass: 0x07, cmdId: 0x84, dataSize: 0x02).resp {
            st.isCharging = chg[9] != 0
        }
        if let dpi = transactLocked(cmdClass: 0x04, cmdId: 0x85, dataSize: 0x07, args: [0x00]).resp {
            st.dpiX = (Int(dpi[9]) << 8) | Int(dpi[10])
            st.dpiY = (Int(dpi[11]) << 8) | Int(dpi[12])
        }

        if !fullTelemetry, let prev = previous, prev.productId == resolvedPid, !prev.firmwareVersion.isEmpty {
            return st
        }

        if let mv = transactLocked(cmdClass: 0x07, cmdId: 0x85, dataSize: 0x04).resp {
            let adc = (Int(mv[9]) << 8) | Int(mv[10])
            st.batteryMillivolts = adc * 2
        }
        if let poll = transactLocked(cmdClass: 0x00, cmdId: 0x85, dataSize: 0x01).resp {
            st.pollingRateCode = poll[8]
            st.pollingRateHz = decodePollingRate(poll[8])
        }
        if let stg = transactLocked(cmdClass: 0x04, cmdId: 0x86, dataSize: 0x26, args: [0x01]).resp {
            st.activeDpiStage = Int(stg[9])
            let cnt = min(5, Int(stg[10]))
            st.dpiStageCount = cnt
            var vals = [Int](repeating: 1600, count: 5)
            for i in 0..<cnt {
                let off = 11 + i * 7
                vals[i] = (Int(stg[off + 1]) << 8) | Int(stg[off + 2])
            }
            st.dpiStages = vals
        }
        if st.dpiStageCount == 0 {
            st.dpiStageCount = 5
            st.activeDpiStage = 3
            st.dpiStages = [400, 800, 1600, 3200, 6400]
        }
        if let idle = transactLocked(cmdClass: 0x07, cmdId: 0x83, dataSize: 0x02).resp {
            st.idleTimeSeconds = (Int(idle[8]) << 8) | Int(idle[9])
        }
        if let low = transactLocked(cmdClass: 0x07, cmdId: 0x81, dataSize: 0x01).resp {
            st.lowBatteryThresholdPercent = Int((Double(low[8]) / 255.0 * 100.0 / 5.0).rounded()) * 5
        }
        if let fw = transactLocked(cmdClass: 0x00, cmdId: 0x81, dataSize: 0x02).resp {
            st.firmwareVersion = String(format: "v%d.%02d", fw[8], fw[9])
        }

        if let r04 = transactLocked(cmdClass: 0x02, cmdId: 0x8C, dataSize: 0x0A, args: [0x01, 0x04, 0x00]).resp,
           let r05 = transactLocked(cmdClass: 0x02, cmdId: 0x8C, dataSize: 0x0A, args: [0x01, 0x05, 0x00]).resp {
            let dec = decodeButtonPairMode(catA: r04[11], b2A: r04[13], b3A: r04[14], catB: r05[11], b2B: r05[13], b3B: r05[14])
            st.thumbButtonsMode = dec.mode
            st.thumbButtonsReversed = dec.reversed
        }
        if let r34 = transactLocked(cmdClass: 0x02, cmdId: 0x8C, dataSize: 0x0A, args: [0x01, 0x34, 0x00]).resp,
           let r35 = transactLocked(cmdClass: 0x02, cmdId: 0x8C, dataSize: 0x0A, args: [0x01, 0x35, 0x00]).resp {
            let dec = decodeButtonPairMode(catA: r34[11], b2A: r34[13], b3A: r34[14], catB: r35[11], b2B: r35[13], b3B: r35[14])
            st.tiltWheelMode = dec.mode
            st.tiltWheelReversed = dec.reversed
        }

        return st
    }
}

// MARK: - Launch at Login Helper (LaunchAgent Plist — Works Without Paid Signing)

enum LaunchAtLoginManager {
    private static let label = "com.burakozyurek.openproclickv2"

    private static var plistURL: URL {
        FileManager.default.homeDirectoryForCurrentUser
            .appendingPathComponent("Library/LaunchAgents/\(label).plist")
    }

    static var isEnabled: Bool {
        FileManager.default.fileExists(atPath: plistURL.path)
    }

    static func setEnabled(_ enable: Bool, startMinimized: Bool) {
        let fm = FileManager.default
        if !enable {
            try? fm.removeItem(at: plistURL)
            return
        }

        guard let execPath = Bundle.main.executablePath else { return }
        var args = [execPath]
        if startMinimized {
            args.append("--tray")
        }

        let dict: [String: Any] = [
            "Label": label,
            "ProgramArguments": args,
            "RunAtLoad": true,
            "ProcessType": "Interactive"
        ]

        let dir = plistURL.deletingLastPathComponent()
        try? fm.createDirectory(at: dir, withIntermediateDirectories: true)
        if let data = try? PropertyListSerialization.data(fromPropertyList: dict, format: .xml, options: 0) {
            try? data.write(to: plistURL, options: .atomic)
        }
    }
}

// MARK: - Custom Views for Dark Control Center GUI

final class FlippedView: NSView {
    override var isFlipped: Bool { true }
}

final class CardView: NSView {
    override var isFlipped: Bool { true }

    override init(frame frameRect: NSRect) {
        super.init(frame: frameRect)
        wantsLayer = true
        layer?.backgroundColor = NSColor(srgbRed: 28/255, green: 30/255, blue: 35/255, alpha: 1.0).cgColor
        layer?.borderColor = NSColor(srgbRed: 48/255, green: 52/255, blue: 60/255, alpha: 1.0).cgColor
        layer?.borderWidth = 1.0
        layer?.cornerRadius = 8.0
    }

    required init?(coder: NSCoder) { nil }
}

final class BatteryBarView: NSView {
    var percent: Int = 0 { didSet { needsDisplay = true } }
    var isCharging: Bool = false { didSet { needsDisplay = true } }

    override func draw(_ dirtyRect: NSRect) {
        let bgPath = NSBezierPath(roundedRect: bounds, xRadius: 5.0, yRadius: 5.0)
        NSColor(srgbRed: 38/255, green: 43/255, blue: 52/255, alpha: 1.0).setFill()
        bgPath.fill()

        let clamped = max(0, min(100, percent))
        let fillW = bounds.width * CGFloat(clamped) / 100.0
        guard fillW > 2 else { return }

        let col: NSColor
        if isCharging {
            col = NSColor(srgbRed: 0, green: 210/255, blue: 1.0, alpha: 1.0)
        } else if clamped <= 15 {
            col = NSColor(srgbRed: 1.0, green: 75/255, blue: 75/255, alpha: 1.0)
        } else if clamped <= 35 {
            col = NSColor(srgbRed: 1.0, green: 200/255, blue: 40/255, alpha: 1.0)
        } else {
            col = NSColor(srgbRed: 68/255, green: 214/255, blue: 44/255, alpha: 1.0)
        }
        col.setFill()
        NSBezierPath(roundedRect: NSRect(x: 0, y: 0, width: fillW, height: bounds.height), xRadius: 5.0, yRadius: 5.0).fill()
    }
}

// Non-activating click-through macOS OSD Toast Banner for Game Boost On/Off
final class GameBoostToastBanner {
    private static var activePanel: NSPanel?
    private static var dismissWork: DispatchWorkItem?

    static func show(title: String, subtitle: String, activated: Bool) {
        dismissWork?.cancel()
        activePanel?.orderOut(nil)
        activePanel = nil

        let w: CGFloat = 320
        let h: CGFloat = 62
        let vf = NSScreen.main?.visibleFrame ?? NSRect(x: 0, y: 0, width: 1440, height: 900)
        let frame = NSRect(x: vf.maxX - w - 16, y: vf.maxY - h - 16, width: w, height: h)

        let panel = NSPanel(
            contentRect: frame,
            styleMask: [.borderless, .nonactivatingPanel],
            backing: .buffered,
            defer: false
        )
        panel.level = .statusBar
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = true
        panel.ignoresMouseEvents = true
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]

        let card = CardView(frame: NSRect(x: 0, y: 0, width: w, height: h))
        let accent = activated
            ? NSColor(srgbRed: 230/255, green: 90/255, blue: 1.0, alpha: 1.0)
            : NSColor(srgbRed: 68/255, green: 214/255, blue: 44/255, alpha: 1.0)

        let stripe = NSView(frame: NSRect(x: 0, y: 0, width: 5, height: h))
        stripe.wantsLayer = true
        stripe.layer?.backgroundColor = accent.cgColor
        card.addSubview(stripe)

        var textX: CGFloat = 16
        if let icon = NSImage(named: "AppIcon") {
            let iv = NSImageView(frame: NSRect(x: 14, y: 13, width: 36, height: 36))
            iv.image = icon
            card.addSubview(iv)
            textX = 58
        }

        let tLbl = NSTextField(labelWithString: title)
        tLbl.frame = NSRect(x: textX, y: 10, width: w - textX - 10, height: 20)
        tLbl.font = .boldSystemFont(ofSize: 12.5)
        tLbl.textColor = accent
        tLbl.lineBreakMode = .byTruncatingTail
        card.addSubview(tLbl)

        let sLbl = NSTextField(labelWithString: subtitle)
        sLbl.frame = NSRect(x: textX, y: 33, width: w - textX - 10, height: 18)
        sLbl.font = .systemFont(ofSize: 11.5)
        sLbl.textColor = NSColor(srgbRed: 220/255, green: 224/255, blue: 232/255, alpha: 1.0)
        sLbl.lineBreakMode = .byTruncatingTail
        card.addSubview(sLbl)

        panel.contentView = card
        panel.orderFrontRegardless()
        activePanel = panel

        let work = DispatchWorkItem {
            panel.orderOut(nil)
            if activePanel === panel { activePanel = nil }
        }
        dismissWork = work
        DispatchQueue.main.asyncAfter(deadline: .now() + 2.6, execute: work)
    }
}

// MARK: - Full Dark Hardware Control Center Window

final class DashboardWindowController: NSWindowController, NSWindowDelegate {
    private unowned let app: AppDelegate
    private var isPopulating = false
    private var hasPendingChanges = false

    private static let bgDark = NSColor(srgbRed: 16/255, green: 18/255, blue: 22/255, alpha: 1.0)
    private static let razerGreen = NSColor(srgbRed: 68/255, green: 214/255, blue: 44/255, alpha: 1.0)
    private static let accentCyan = NSColor(srgbRed: 0, green: 210/255, blue: 1.0, alpha: 1.0)
    private static let accentMagenta = NSColor(srgbRed: 230/255, green: 90/255, blue: 1.0, alpha: 1.0)
    private static let accentAmber = NSColor(srgbRed: 1.0, green: 195/255, blue: 50/255, alpha: 1.0)
    private static let textPrimary = NSColor(srgbRed: 240/255, green: 242/255, blue: 245/255, alpha: 1.0)
    private static let textSecondary = NSColor(srgbRed: 150/255, green: 157/255, blue: 170/255, alpha: 1.0)

    private var lblDeviceTitle: NSTextField!
    private var lblConnectionBadge: NSTextField!
    private var lblBatteryBig: NSTextField!
    private var lblBatterySub: NSTextField!
    private var lblLastChargedCard: NSTextField!
    private var batteryBar: BatteryBarView!

    private var btnPollRates: [NSButton] = []
    private let pollRateValues = [125, 250, 500, 1000]
    private var stagedPollingRate = 250
    private var chkSyncMonitor: NSButton!
    private var chkGameBoost: NSButton!
    private var chkNotifyBoostOn: NSButton!
    private var chkNotifyBoostOff: NSButton!
    private var lblGameBoostStatus: NSTextField!
    private var stagedCustomGames = Set<String>()
    private var stagedExcludedApps = Set<String>()
    private var customGamesModified = false
    private var excludedAppsModified = false

    private var sldActiveDpi: NSSlider!
    private var txtActiveDpi: NSTextField!
    private var btnStages: [NSButton] = []
    private var txtStages: [NSTextField] = []
    private var selectedStageIndex = 2
    private var activeDpiEdited = false
    private var stagesEdited = false

    private var popThumbMode: NSPopUpButton!
    private var chkThumbReverse: NSButton!
    private var popTiltMode: NSPopUpButton!
    private var chkTiltReverse: NSButton!

    private var popIdleMinutes: NSPopUpButton!
    private var popLowBatPct: NSPopUpButton!
    private var popChromaEffect: NSPopUpButton!
    private var colorWell: NSColorWell!
    private var sldBrightness: NSSlider!
    private var lblBrightnessVal: NSTextField!
    private var chkLowBatRedRgb: NSButton!
    private var chromaEdited = false

    private var chkAutoStart: NSButton!
    private var chkStartMinimized: NSButton!
    private var popRefreshInterval: NSPopUpButton!

    private var lblApplyStatus: NSTextField!
    private var btnApply: NSButton!

    init(app: AppDelegate) {
        self.app = app
        let win = NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 880, height: 708),
            styleMask: [.titled, .closable, .miniaturizable],
            backing: .buffered,
            defer: false
        )
        win.title = "Razer Pro Click V2 — Hardware Control Center"
        win.appearance = NSAppearance(named: .darkAqua)
        win.backgroundColor = Self.bgDark
        win.isReleasedWhenClosed = false
        win.center()
        super.init(window: win)
        win.delegate = self

        let root = FlippedView(frame: NSRect(x: 0, y: 0, width: 880, height: 708))
        win.contentView = root
        buildUi(in: root)
        refreshFromContext(forceReload: true)
    }

    required init?(coder: NSCoder) { nil }

    func windowWillClose(_ notification: Notification) {
        app.onDashboardClosed()
    }

    private func makeLabel(_ text: String, frame: NSRect, font: NSFont, color: NSColor, align: NSTextAlignment = .left) -> NSTextField {
        let tf = NSTextField(labelWithString: text)
        tf.frame = frame
        tf.font = font
        tf.textColor = color
        tf.alignment = align
        tf.lineBreakMode = .byTruncatingTail
        return tf
    }

    private func makeButton(_ title: String, frame: NSRect, action: Selector) -> NSButton {
        let b = NSButton(title: title, target: self, action: action)
        b.frame = frame
        b.bezelStyle = .regularSquare
        b.isBordered = false
        b.wantsLayer = true
        b.layer?.backgroundColor = NSColor(srgbRed: 40/255, green: 45/255, blue: 55/255, alpha: 1.0).cgColor
        b.layer?.borderColor = NSColor(srgbRed: 58/255, green: 64/255, blue: 76/255, alpha: 1.0).cgColor
        b.layer?.borderWidth = 1.0
        b.layer?.cornerRadius = 5.0
        b.font = NSFont.boldSystemFont(ofSize: 12)
        b.contentTintColor = Self.textPrimary
        return b
    }

    private func buildUi(in root: NSView) {
        let leftX: CGFloat = 16
        let rightX: CGFloat = 446
        let halfW: CGFloat = 418
        let fullW: CGFloat = 848

        // 1. HERO HEADER CARD (x=16, y=14, w=848, h=102)
        let cardHero = CardView(frame: NSRect(x: leftX, y: 14, width: fullW, height: 102))
        root.addSubview(cardHero)

        if let appIcon = NSImage(named: "AppIcon") {
            let iv = NSImageView(frame: NSRect(x: 16, y: 12, width: 48, height: 48))
            iv.image = appIcon
            iv.imageScaling = .scaleProportionallyUpOrDown
            cardHero.addSubview(iv)
        }

        lblDeviceTitle = makeLabel("Razer Pro Click V2", frame: NSRect(x: 76, y: 11, width: 336, height: 26), font: .boldSystemFont(ofSize: 18), color: Self.razerGreen)
        cardHero.addSubview(lblDeviceTitle)

        lblConnectionBadge = makeLabel("2.4GHz Wireless  •  PID_00D1  •  FW v1.00", frame: NSRect(x: 76, y: 41, width: 336, height: 18), font: .systemFont(ofSize: 11.5), color: Self.textSecondary)
        cardHero.addSubview(lblConnectionBadge)

        lblBatterySub = makeLabel("Reading telemetry...", frame: NSRect(x: 416, y: 14, width: 300, height: 18), font: .systemFont(ofSize: 11.5), color: Self.textPrimary, align: .right)
        cardHero.addSubview(lblBatterySub)

        lblLastChargedCard = makeLabel("Last Charged: --", frame: NSRect(x: 416, y: 41, width: 300, height: 18), font: .systemFont(ofSize: 11.5), color: Self.textSecondary, align: .right)
        cardHero.addSubview(lblLastChargedCard)

        lblBatteryBig = makeLabel("--%", frame: NSRect(x: 720, y: 11, width: 112, height: 44), font: .boldSystemFont(ofSize: 28), color: Self.razerGreen, align: .right)
        cardHero.addSubview(lblBatteryBig)

        batteryBar = BatteryBarView(frame: NSRect(x: 16, y: 74, width: fullW - 32, height: 12))
        cardHero.addSubview(batteryBar)

        // 2A. TOP-LEFT CARD: POLLING RATE & GAME BOOST (x=16, y=128, w=418, h=226)
        let cardPoll = CardView(frame: NSRect(x: leftX, y: 128, width: halfW, height: 226))
        root.addSubview(cardPoll)

        cardPoll.addSubview(makeLabel("POLLING RATE & GAME BOOST", frame: NSRect(x: 16, y: 12, width: 386, height: 18), font: .boldSystemFont(ofSize: 11), color: Self.razerGreen))

        for (i, rate) in pollRateValues.enumerated() {
            let b = makeButton("\(rate) Hz", frame: NSRect(x: 16 + CGFloat(i) * 98, y: 36, width: 92, height: 32), action: #selector(onPollRateClicked(_:)))
            b.tag = rate
            cardPoll.addSubview(b)
            btnPollRates.append(b)
        }

        let dispHz = MacSystemHelper.primaryDisplayRefreshRate()
        let syncHz = MacSystemHelper.closestSupportedPollingRate(forDisplayHz: dispHz)

        chkSyncMonitor = NSButton(checkboxWithTitle: "Sync Desktop Rate with Display (\(dispHz) Hz → \(syncHz) Hz)", target: self, action: #selector(onSyncMonitorChanged))
        chkSyncMonitor.frame = NSRect(x: 16, y: 78, width: 386, height: 20)
        cardPoll.addSubview(chkSyncMonitor)

        chkGameBoost = NSButton(checkboxWithTitle: "Auto-Boost to 1000 Hz in Games (Desktop Apps Excluded)", target: self, action: #selector(onControlEdited))
        chkGameBoost.frame = NSRect(x: 16, y: 103, width: 386, height: 20)
        cardPoll.addSubview(chkGameBoost)

        chkNotifyBoostOn = NSButton(checkboxWithTitle: "Notify When Activated", target: self, action: #selector(onControlEdited))
        chkNotifyBoostOn.frame = NSRect(x: 16, y: 128, width: 185, height: 20)
        cardPoll.addSubview(chkNotifyBoostOn)

        chkNotifyBoostOff = NSButton(checkboxWithTitle: "Notify When Disabled", target: self, action: #selector(onControlEdited))
        chkNotifyBoostOff.frame = NSRect(x: 214, y: 128, width: 185, height: 20)
        cardPoll.addSubview(chkNotifyBoostOff)

        lblGameBoostStatus = makeLabel("Game Boost: Standby", frame: NSRect(x: 16, y: 156, width: 386, height: 18), font: .boldSystemFont(ofSize: 11), color: Self.razerGreen)
        cardPoll.addSubview(lblGameBoostStatus)

        let btnAddGame = makeButton("+ Add Game", frame: NSRect(x: 16, y: 184, width: 124, height: 28), action: #selector(onAddGameClicked))
        btnAddGame.font = .systemFont(ofSize: 11)
        cardPoll.addSubview(btnAddGame)

        let btnExcludeApp = makeButton("Exclude App", frame: NSRect(x: 147, y: 184, width: 124, height: 28), action: #selector(onExcludeAppClicked))
        btnExcludeApp.font = .systemFont(ofSize: 11)
        cardPoll.addSubview(btnExcludeApp)

        let btnClearGames = makeButton("Reset Lists", frame: NSRect(x: 278, y: 184, width: 124, height: 28), action: #selector(onClearGamesClicked))
        btnClearGames.font = .systemFont(ofSize: 11)
        cardPoll.addSubview(btnClearGames)

        // 2B. TOP-RIGHT CARD: DPI SENSITIVITY & 5 STAGES (x=446, y=128, w=418, h=226)
        let cardDpi = CardView(frame: NSRect(x: rightX, y: 128, width: halfW, height: 226))
        root.addSubview(cardDpi)

        cardDpi.addSubview(makeLabel("DPI SENSITIVITY & ONBOARD STAGES", frame: NSRect(x: 16, y: 12, width: 386, height: 18), font: .boldSystemFont(ofSize: 11), color: Self.razerGreen))
        cardDpi.addSubview(makeLabel("Active Sensitivity (100 – 30,000 DPI):", frame: NSRect(x: 16, y: 42, width: 280, height: 20), font: .systemFont(ofSize: 12), color: Self.textSecondary))

        txtActiveDpi = NSTextField(string: "1600")
        txtActiveDpi.frame = NSRect(x: 312, y: 39, width: 90, height: 24)
        txtActiveDpi.alignment = .center
        txtActiveDpi.target = self
        txtActiveDpi.action = #selector(onDpiTextChanged)
        cardDpi.addSubview(txtActiveDpi)

        sldActiveDpi = NSSlider(value: 1600, minValue: 100, maxValue: 30000, target: self, action: #selector(onDpiSliderChanged))
        sldActiveDpi.frame = NSRect(x: 16, y: 76, width: 386, height: 24)
        cardDpi.addSubview(sldActiveDpi)

        cardDpi.addSubview(makeLabel("Onboard Hardware Stages (click stage to activate):", frame: NSRect(x: 16, y: 114, width: 386, height: 18), font: .systemFont(ofSize: 11.5), color: Self.textSecondary))

        let defStages = [400, 800, 1600, 3200, 6400]
        for i in 0..<5 {
            let stgX = 16 + CGFloat(i) * 78
            let stgBtn = makeButton("Stage \(i + 1)", frame: NSRect(x: stgX, y: 140, width: 74, height: 28), action: #selector(onStageButtonClicked(_:)))
            stgBtn.tag = i
            stgBtn.font = .boldSystemFont(ofSize: 10.5)
            cardDpi.addSubview(stgBtn)
            btnStages.append(stgBtn)

            let tf = NSTextField(string: "\(defStages[i])")
            tf.frame = NSRect(x: stgX, y: 176, width: 74, height: 24)
            tf.alignment = .center
            tf.target = self
            tf.action = #selector(onStageTextChanged)
            cardDpi.addSubview(tf)
            txtStages.append(tf)
        }
        updateStageHighlights()

        // 3. MIDDLE FULL-WIDTH CARD: 2-COLUMN BUTTON REMAPPING (x=16, y=366, w=848, h=106)
        let cardBtn = CardView(frame: NSRect(x: leftX, y: 366, width: fullW, height: 106))
        root.addSubview(cardBtn)

        cardBtn.addSubview(makeLabel("ONBOARD HARDWARE BUTTON REMAPPING (STORED IN MOUSE FLASH)", frame: NSRect(x: 16, y: 12, width: 600, height: 18), font: .boldSystemFont(ofSize: 11), color: Self.razerGreen))

        cardBtn.addSubview(makeLabel("Thumb Side Buttons (Buttons 4 & 5)", frame: NSRect(x: 16, y: 38, width: 290, height: 20), font: .systemFont(ofSize: 12), color: Self.textPrimary))
        chkThumbReverse = NSButton(checkboxWithTitle: "Reverse", target: self, action: #selector(onControlEdited))
        chkThumbReverse.frame = NSRect(x: 336, y: 38, width: 76, height: 20)
        cardBtn.addSubview(chkThumbReverse)

        popThumbMode = NSPopUpButton(frame: NSRect(x: 16, y: 62, width: 392, height: 26), pullsDown: false)
        popThumbMode.addItems(withTitles: RazerMacHid.buttonPairLabels)
        popThumbMode.target = self
        popThumbMode.action = #selector(onControlEdited)
        cardBtn.addSubview(popThumbMode)

        cardBtn.addSubview(makeLabel("Scroll Wheel Tilt (Left & Right Tilt)", frame: NSRect(x: 440, y: 38, width: 290, height: 20), font: .systemFont(ofSize: 12), color: Self.textPrimary))
        chkTiltReverse = NSButton(checkboxWithTitle: "Reverse", target: self, action: #selector(onControlEdited))
        chkTiltReverse.frame = NSRect(x: 760, y: 38, width: 76, height: 20)
        cardBtn.addSubview(chkTiltReverse)

        popTiltMode = NSPopUpButton(frame: NSRect(x: 440, y: 62, width: 392, height: 26), pullsDown: false)
        popTiltMode.addItems(withTitles: RazerMacHid.buttonPairLabels)
        popTiltMode.target = self
        popTiltMode.action = #selector(onControlEdited)
        cardBtn.addSubview(popTiltMode)

        // 4A. BOTTOM-LEFT CARD: CHROMA UNDERGLOW LIGHTING (x=16, y=484, w=418, h=158)
        let cardChroma = CardView(frame: NSRect(x: leftX, y: 484, width: halfW, height: 158))
        root.addSubview(cardChroma)

        cardChroma.addSubview(makeLabel("CHROMA UNDERGLOW LIGHTING", frame: NSRect(x: 16, y: 12, width: 386, height: 18), font: .boldSystemFont(ofSize: 11), color: Self.razerGreen))

        cardChroma.addSubview(makeLabel("Effect:", frame: NSRect(x: 16, y: 42, width: 56, height: 20), font: .systemFont(ofSize: 12), color: Self.textSecondary))
        popChromaEffect = NSPopUpButton(frame: NSRect(x: 76, y: 38, width: 256, height: 26), pullsDown: false)
        popChromaEffect.addItems(withTitles: ["Off (Battery Saver)", "Spectrum Cycling", "Wave", "Static Color", "Breathing Color"])
        popChromaEffect.target = self
        popChromaEffect.action = #selector(onChromaEdited)
        cardChroma.addSubview(popChromaEffect)

        colorWell = NSColorWell(frame: NSRect(x: 342, y: 38, width: 60, height: 26))
        colorWell.color = Self.razerGreen
        colorWell.target = self
        colorWell.action = #selector(onChromaEdited)
        cardChroma.addSubview(colorWell)

        cardChroma.addSubview(makeLabel("Brightness:", frame: NSRect(x: 16, y: 82, width: 74, height: 20), font: .systemFont(ofSize: 12), color: Self.textSecondary))
        sldBrightness = NSSlider(value: 100, minValue: 0, maxValue: 100, target: self, action: #selector(onBrightnessChanged))
        sldBrightness.frame = NSRect(x: 94, y: 80, width: 258, height: 22)
        cardChroma.addSubview(sldBrightness)

        lblBrightnessVal = makeLabel("100%", frame: NSRect(x: 356, y: 82, width: 46, height: 20), font: .systemFont(ofSize: 12), color: Self.textPrimary, align: .right)
        cardChroma.addSubview(lblBrightnessVal)

        chkLowBatRedRgb = NSButton(checkboxWithTitle: "Red RGB Alert When Below Low-Battery Threshold", target: self, action: #selector(onControlEdited))
        chkLowBatRedRgb.frame = NSRect(x: 16, y: 118, width: 386, height: 22)
        cardChroma.addSubview(chkLowBatRedRgb)

        // 4B. BOTTOM-RIGHT CARD: POWER SAVING & MENU BAR (x=446, y=484, w=418, h=158)
        let cardPower = CardView(frame: NSRect(x: rightX, y: 484, width: halfW, height: 158))
        root.addSubview(cardPower)

        cardPower.addSubview(makeLabel("POWER SAVING & MENU BAR", frame: NSRect(x: 16, y: 12, width: 386, height: 18), font: .boldSystemFont(ofSize: 11), color: Self.razerGreen))

        cardPower.addSubview(makeLabel("Idle Sleep:", frame: NSRect(x: 16, y: 42, width: 68, height: 20), font: .systemFont(ofSize: 12), color: Self.textSecondary))
        popIdleMinutes = NSPopUpButton(frame: NSRect(x: 88, y: 38, width: 106, height: 26), pullsDown: false)
        popIdleMinutes.addItems(withTitles: ["1 min", "2 min", "3 min", "5 min", "10 min", "15 min"])
        popIdleMinutes.target = self
        popIdleMinutes.action = #selector(onControlEdited)
        cardPower.addSubview(popIdleMinutes)

        cardPower.addSubview(makeLabel("Low Bat Warn:", frame: NSRect(x: 210, y: 42, width: 88, height: 20), font: .systemFont(ofSize: 12), color: Self.textSecondary))
        popLowBatPct = NSPopUpButton(frame: NSRect(x: 302, y: 38, width: 100, height: 26), pullsDown: false)
        popLowBatPct.addItems(withTitles: ["5%", "10%", "15%", "20%", "25%", "30%"])
        popLowBatPct.target = self
        popLowBatPct.action = #selector(onControlEdited)
        cardPower.addSubview(popLowBatPct)

        cardPower.addSubview(makeLabel("Telemetry Poll:", frame: NSRect(x: 16, y: 82, width: 98, height: 20), font: .systemFont(ofSize: 12), color: Self.textSecondary))
        popRefreshInterval = NSPopUpButton(frame: NSRect(x: 118, y: 78, width: 284, height: 26), pullsDown: false)
        popRefreshInterval.addItems(withTitles: ["Every 10 Seconds", "Every 30 Seconds", "Every 1 Minute", "Every 5 Minutes"])
        popRefreshInterval.target = self
        popRefreshInterval.action = #selector(onControlEdited)
        cardPower.addSubview(popRefreshInterval)

        chkAutoStart = NSButton(checkboxWithTitle: "Start at Login", target: self, action: #selector(onControlEdited))
        chkAutoStart.frame = NSRect(x: 16, y: 118, width: 170, height: 22)
        cardPower.addSubview(chkAutoStart)

        chkStartMinimized = NSButton(checkboxWithTitle: "Start Minimized to Menu Bar", target: self, action: #selector(onControlEdited))
        chkStartMinimized.frame = NSRect(x: 196, y: 118, width: 210, height: 22)
        cardPower.addSubview(chkStartMinimized)

        // 5. BOTTOM ACTION BAR (y=656, h=36)
        let barY: CGFloat = 656
        let btnRefresh = makeButton("Refresh", frame: NSRect(x: leftX, y: barY, width: 104, height: 36), action: #selector(onRefreshClicked))
        root.addSubview(btnRefresh)

        lblApplyStatus = makeLabel("Synced with mouse", frame: NSRect(x: leftX + 116, y: barY + 9, width: 465, height: 20), font: .systemFont(ofSize: 11.5), color: Self.textSecondary)
        root.addSubview(lblApplyStatus)

        let btnDefaults = makeButton("Defaults", frame: NSRect(x: leftX + fullW - 254, y: barY, width: 114, height: 36), action: #selector(onDefaultsClicked))
        root.addSubview(btnDefaults)

        btnApply = makeButton("Apply Changes", frame: NSRect(x: leftX + fullW - 132, y: barY, width: 132, height: 36), action: #selector(onApplyClicked))
        btnApply.layer?.backgroundColor = Self.razerGreen.cgColor
        btnApply.layer?.borderColor = Self.razerGreen.cgColor
        btnApply.contentTintColor = .black
        root.addSubview(btnApply)
    }

    private func updatePollHighlights() {
        for (i, rate) in pollRateValues.enumerated() {
            let active = (rate == stagedPollingRate)
            btnPollRates[i].layer?.backgroundColor = active ? Self.razerGreen.cgColor : NSColor(srgbRed: 36/255, green: 40/255, blue: 48/255, alpha: 1.0).cgColor
            btnPollRates[i].layer?.borderColor = active ? Self.razerGreen.cgColor : NSColor(srgbRed: 48/255, green: 52/255, blue: 60/255, alpha: 1.0).cgColor
            btnPollRates[i].contentTintColor = active ? .black : Self.textPrimary
        }
    }

    private func updateStageHighlights() {
        for i in 0..<btnStages.count {
            let active = (i == selectedStageIndex)
            btnStages[i].layer?.backgroundColor = active ? Self.razerGreen.cgColor : NSColor(srgbRed: 36/255, green: 40/255, blue: 48/255, alpha: 1.0).cgColor
            btnStages[i].layer?.borderColor = active ? Self.razerGreen.cgColor : NSColor(srgbRed: 48/255, green: 52/255, blue: 60/255, alpha: 1.0).cgColor
            btnStages[i].contentTintColor = active ? .black : Self.textSecondary
        }
    }

    private func markPending(_ msg: String = "Unsaved changes — click Apply Changes to save") {
        guard !isPopulating else { return }
        hasPendingChanges = true
        lblApplyStatus.stringValue = msg
        lblApplyStatus.textColor = Self.accentAmber
    }

    @objc private func onControlEdited() {
        markPending()
    }

    @objc private func onChromaEdited() {
        guard !isPopulating else { return }
        chromaEdited = true
        markPending()
    }

    @objc private func onBrightnessChanged() {
        guard !isPopulating else { return }
        let v = Int(sldBrightness.doubleValue.rounded())
        lblBrightnessVal.stringValue = "\(v)%"
        chromaEdited = true
        markPending()
    }

    @objc private func onPollRateClicked(_ sender: NSButton) {
        guard !isPopulating else { return }
        stagedPollingRate = sender.tag
        isPopulating = true
        chkSyncMonitor.state = .off
        isPopulating = false
        updatePollHighlights()
        markPending("Pending polling rate change — click Apply Changes to save")
    }

    @objc private func onSyncMonitorChanged() {
        guard !isPopulating else { return }
        if chkSyncMonitor.state == .on {
            let hz = MacSystemHelper.primaryDisplayRefreshRate()
            stagedPollingRate = MacSystemHelper.closestSupportedPollingRate(forDisplayHz: hz)
            updatePollHighlights()
        }
        markPending()
    }

    @objc private func onDpiSliderChanged() {
        guard !isPopulating else { return }
        let snapped = max(100, min(30000, Int((sldActiveDpi.doubleValue / 50.0).rounded()) * 50))
        isPopulating = true
        txtActiveDpi.stringValue = "\(snapped)"
        isPopulating = false
        activeDpiEdited = true
        markPending()
    }

    @objc private func onDpiTextChanged() {
        guard !isPopulating else { return }
        let val = max(100, min(30000, Int(txtActiveDpi.stringValue) ?? 1600))
        isPopulating = true
        txtActiveDpi.stringValue = "\(val)"
        sldActiveDpi.integerValue = val
        isPopulating = false
        activeDpiEdited = true
        markPending()
    }

    @objc private func onStageButtonClicked(_ sender: NSButton) {
        guard !isPopulating else { return }
        selectedStageIndex = sender.tag
        updateStageHighlights()
        let stageVal = max(100, min(30000, Int(txtStages[selectedStageIndex].stringValue) ?? 1600))
        isPopulating = true
        txtActiveDpi.stringValue = "\(stageVal)"
        sldActiveDpi.integerValue = stageVal
        isPopulating = false
        stagesEdited = true
        activeDpiEdited = true
        markPending()
    }

    @objc private func onStageTextChanged() {
        guard !isPopulating else { return }
        stagesEdited = true
        markPending()
    }

    @objc private func onAddGameClicked() {
        let panel = NSOpenPanel()
        panel.title = "Select a macOS Game (.app) to Trigger 1000 Hz Polling Rate"
        panel.allowedContentTypes = [.applicationBundle, .unixExecutable]
        panel.allowsMultipleSelection = false
        panel.directoryURL = URL(fileURLWithPath: "/Applications")
        if panel.runModal() == .OK, let url = panel.url {
            let gameName = url.deletingPathExtension().lastPathComponent
            if !gameName.isEmpty {
                stagedExcludedApps.remove(gameName)
                stagedCustomGames.insert(gameName)
                customGamesModified = true
                excludedAppsModified = true
                markPending("Added '\(gameName)' to games — click Apply Changes")
            }
        }
    }

    @objc private func onExcludeAppClicked() {
        let panel = NSOpenPanel()
        panel.title = "Select a Desktop App (.app) to Never Trigger Game Boost"
        panel.allowedContentTypes = [.applicationBundle, .unixExecutable]
        panel.allowsMultipleSelection = false
        panel.directoryURL = URL(fileURLWithPath: "/Applications")
        if panel.runModal() == .OK, let url = panel.url {
            let appName = url.deletingPathExtension().lastPathComponent
            if !appName.isEmpty {
                stagedCustomGames.remove(appName)
                stagedExcludedApps.insert(appName)
                customGamesModified = true
                excludedAppsModified = true
                markPending("Excluded '\(appName)' — click Apply Changes")
            }
        }
    }

    @objc private func onClearGamesClicked() {
        stagedCustomGames.removeAll()
        stagedExcludedApps.removeAll()
        customGamesModified = true
        excludedAppsModified = true
        markPending("Reset custom game & excluded app lists — click Apply Changes")
    }

    @objc private func onRefreshClicked() {
        app.forceRefreshSync(fullTelemetry: true)
        refreshFromContext(forceReload: true)
        lblApplyStatus.stringValue = "Telemetry refreshed from mouse"
        lblApplyStatus.textColor = Self.textSecondary
    }

    @objc private func onDefaultsClicked() {
        isPopulating = true
        stagedPollingRate = 250
        chkSyncMonitor.state = .off
        chkGameBoost.state = .on
        chkNotifyBoostOn.state = .on
        chkNotifyBoostOff.state = .on
        updatePollHighlights()

        stagedCustomGames.removeAll()
        stagedExcludedApps.removeAll()
        customGamesModified = true
        excludedAppsModified = true

        let def = [400, 800, 1600, 3200, 6400]
        for i in 0..<5 {
            txtStages[i].stringValue = "\(def[i])"
        }
        selectedStageIndex = 2
        updateStageHighlights()
        txtActiveDpi.stringValue = "1600"
        sldActiveDpi.integerValue = 1600
        activeDpiEdited = true
        stagesEdited = true

        popThumbMode.selectItem(at: 2)
        chkThumbReverse.state = .off
        popTiltMode.selectItem(at: 0)
        chkTiltReverse.state = .off

        popIdleMinutes.selectItem(at: 0)
        popLowBatPct.selectItem(at: 2)
        popChromaEffect.selectItem(at: 1)
        colorWell.color = Self.razerGreen
        sldBrightness.integerValue = 100
        lblBrightnessVal.stringValue = "100%"
        chkLowBatRedRgb.state = .on
        chromaEdited = true

        chkAutoStart.state = .off
        chkStartMinimized.state = .on
        popRefreshInterval.selectItem(at: 1)
        isPopulating = false

        markPending("Defaults loaded — click Apply Changes to write to mouse")
    }

    @objc private func onApplyClicked() {
        window?.makeFirstResponder(nil)
        btnApply.isEnabled = false
        lblApplyStatus.stringValue = "Applying settings to mouse..."
        lblApplyStatus.textColor = Self.accentCyan

        let prev = app.currentStatus
        let syncMon = (chkSyncMonitor.state == .on)
        let boost = (chkGameBoost.state == .on)
        let notifyOn = (chkNotifyBoostOn.state == .on)
        let notifyOff = (chkNotifyBoostOff.state == .on)
        let pollRate = stagedPollingRate
        let doStages = stagesEdited
        let doDpi = activeDpiEdited
        let activeDpiVal = max(100, min(30000, Int(txtActiveDpi.stringValue) ?? Int(sldActiveDpi.doubleValue.rounded())))
        let activeStageIdx = selectedStageIndex + 1
        var stageVals = [Int](repeating: 1600, count: 5)
        for i in 0..<5 {
            stageVals[i] = max(100, min(30000, Int(txtStages[i].stringValue) ?? 1600))
        }
        let thumbMode = popThumbMode.indexOfSelectedItem + 1
        let thumbRev = (chkThumbReverse.state == .on)
        let tiltMode = popTiltMode.indexOfSelectedItem + 1
        let tiltRev = (chkTiltReverse.state == .on)
        let minsArr = [1, 2, 3, 5, 10, 15]
        let idleSecs = minsArr[max(0, popIdleMinutes.indexOfSelectedItem)] * 60
        let pctsArr = [5, 10, 15, 20, 25, 30]
        let lowBatPct = pctsArr[max(0, popLowBatPct.indexOfSelectedItem)]
        let doChroma = chromaEdited
        let chromaMode = max(0, popChromaEffect.indexOfSelectedItem)
        let chromaCol = colorWell.color
        let brightPct = Int(sldBrightness.doubleValue.rounded())
        let lowRed = (chkLowBatRedRgb.state == .on)
        let autoStart = (chkAutoStart.state == .on)
        let startMin = (chkStartMinimized.state == .on)
        let secsArr = [10, 30, 60, 300]
        let refSec = secsArr[max(0, popRefreshInterval.indexOfSelectedItem)]
        let gamesMod = customGamesModified
        let gamesCopy = stagedCustomGames
        let exclMod = excludedAppsModified
        let exclCopy = stagedExcludedApps

        DispatchQueue.global(qos: .userInitiated).async {
            if gamesMod {
                DispatchQueue.main.sync { self.app.setCustomGames(gamesCopy) }
            }
            if exclMod {
                DispatchQueue.main.sync { self.app.setExcludedApps(exclCopy) }
            }
            DispatchQueue.main.sync {
                self.app.setGameBoostNotifications(notifyOn: notifyOn, notifyOff: notifyOff)
                self.app.setGameBoost(boost, refresh: false)
                self.app.setSyncWithDisplay(syncMon, refresh: false)
                if !syncMon {
                    self.app.setDesktopPollingRate(pollRate, refresh: false)
                }
            }

            if doStages {
                _ = RazerMacHid.setDpiStages(activeStageOneBased: activeStageIdx, stages: stageVals)
            }
            if doDpi {
                _ = RazerMacHid.setDpi(activeDpiVal)
            }
            if thumbMode >= 1 {
                _ = RazerMacHid.setButtonPairMode(isThumbSidePair: true, mode: thumbMode, reversed: thumbRev)
            }
            if tiltMode >= 1 {
                _ = RazerMacHid.setButtonPairMode(isThumbSidePair: false, mode: tiltMode, reversed: tiltRev)
            }
            if prev == nil || prev?.idleTimeSeconds != idleSecs {
                _ = RazerMacHid.setIdleTime(seconds: idleSecs)
            }
            if prev == nil || prev?.lowBatteryThresholdPercent != lowBatPct {
                _ = RazerMacHid.setLowBatteryThreshold(percent: lowBatPct)
            }

            DispatchQueue.main.sync {
                self.app.setLowBatRedRgb(lowRed)
                if doChroma {
                    self.app.setPreferredChroma(effect: chromaMode, color: chromaCol, brightness: brightPct)
                }
            }
            if doChroma {
                let bByte = UInt8((Double(brightPct) / 100.0 * 255.0).rounded())
                _ = RazerMacHid.setChromaLighting(mode: chromaMode, color: chromaCol, brightness: bByte)
            }

            let fresh = RazerMacHid.getStatus(fullTelemetry: true, previous: prev)

            DispatchQueue.main.async {
                self.app.setStartMinimized(startMin)
                self.app.setAutoStart(autoStart)
                self.app.setRefreshInterval(refSec)

                self.hasPendingChanges = false
                self.activeDpiEdited = false
                self.stagesEdited = false
                self.chromaEdited = false
                self.customGamesModified = false
                self.excludedAppsModified = false

                self.app.applyPolledStatus(fresh)
                self.refreshFromContext(forceReload: true)
                self.btnApply.isEnabled = true

                if fresh?.isBluetooth == true {
                    self.lblApplyStatus.stringValue = "App preferences saved (use 2.4GHz or USB-C to write hardware settings)"
                    self.lblApplyStatus.textColor = Self.accentAmber
                } else {
                    self.lblApplyStatus.stringValue = "All settings applied and saved"
                    self.lblApplyStatus.textColor = Self.razerGreen
                }
            }
        }
    }

    func refreshFromContext(forceReload: Bool) {
        isPopulating = true
        defer { isPopulating = false }

        let st = app.currentStatus

        if !app.autoGameBoostEnabled {
            lblGameBoostStatus.stringValue = "Game Boost: Disabled"
            lblGameBoostStatus.textColor = Self.textSecondary
        } else if app.isGameBoostActive, let g = app.activeGameName {
            lblGameBoostStatus.stringValue = "Game Boost: ACTIVE (1000 Hz — \(g))"
            lblGameBoostStatus.textColor = Self.accentMagenta
        } else {
            lblGameBoostStatus.stringValue = "Game Boost: Standby (\(app.desktopPollingRate) Hz Desktop → 1000 Hz In-Game)"
            lblGameBoostStatus.textColor = Self.razerGreen
        }

        lblLastChargedCard.stringValue = "Last Charged: \(app.lastChargedTime.isEmpty ? "Not recorded yet" : app.lastChargedTime)"

        if let st = st {
            lblDeviceTitle.stringValue = st.deviceName
            lblConnectionBadge.stringValue = st.isBluetooth
                ? "Bluetooth LE (HOGP)  •  Onboard Profile Active"
                : String(format: "%@  •  PID_%04X  •  FW %@", st.connectionMode, st.productId, st.firmwareVersion)

            let shownPct = app.displayedBatteryPercent
            batteryBar.percent = shownPct
            batteryBar.isCharging = st.isCharging
            lblBatteryBig.stringValue = "\(shownPct)%"
            lblBatteryBig.textColor = st.isCharging ? Self.accentCyan : (shownPct <= 15 ? NSColor(srgbRed: 1, green: 80/255, blue: 80/255, alpha: 1) : Self.razerGreen)

            if st.isBluetooth {
                lblBatterySub.stringValue = "Bluetooth Battery Service  •  ~125 Hz BLE"
            } else {
                let stateStr = (!st.isAwake && st.batteryRaw == 0) ? "Sleeping (Idle)" : (st.isCharging ? "Charging" : "Discharging")
                let mvStr = st.batteryMillivolts > 0 ? String(format: "  •  %.2f V (%d mV)", Double(st.batteryMillivolts) / 1000.0, st.batteryMillivolts) : ""
                lblBatterySub.stringValue = "\(stateStr)\(mvStr)  •  Raw \(st.batteryRaw)/255"
            }
        } else {
            lblDeviceTitle.stringValue = "Razer Pro Click V2 (Disconnected)"
            lblConnectionBadge.stringValue = "Connect via 2.4GHz USB receiver, USB-C cable, or Bluetooth LE"
            lblBatteryBig.stringValue = "--%"
            lblBatterySub.stringValue = "Device not found"
            batteryBar.percent = 0
        }

        if !forceReload && hasPendingChanges {
            return
        }

        hasPendingChanges = false
        stagedCustomGames = app.customGames
        stagedExcludedApps = app.excludedApps
        chkAutoStart.state = LaunchAtLoginManager.isEnabled ? .on : .off
        chkStartMinimized.state = app.startMinimized ? .on : .off
        chkSyncMonitor.state = app.syncWithDisplay ? .on : .off
        chkGameBoost.state = app.autoGameBoostEnabled ? .on : .off
        chkNotifyBoostOn.state = app.notifyGameBoostOn ? .on : .off
        chkNotifyBoostOff.state = app.notifyGameBoostOff ? .on : .off

        popChromaEffect.selectItem(at: max(0, min(4, app.preferredChromaEffect)))
        colorWell.color = app.preferredChromaColor
        sldBrightness.integerValue = app.preferredChromaBrightness
        lblBrightnessVal.stringValue = "\(app.preferredChromaBrightness)%"
        chkLowBatRedRgb.state = app.lowBatRedRgbEnabled ? .on : .off

        let secs = [10, 30, 60, 300]
        popRefreshInterval.selectItem(at: secs.firstIndex(of: app.refreshSeconds) ?? 1)

        stagedPollingRate = (st != nil && !app.isGameBoostActive && (st?.pollingRateHz ?? 0) > 0)
            ? (st?.pollingRateHz ?? app.desktopPollingRate)
            : app.desktopPollingRate
        updatePollHighlights()

        if let st = st {
            if st.dpiX >= 100 && st.dpiX <= 30000 {
                sldActiveDpi.integerValue = st.dpiX
                txtActiveDpi.stringValue = "\(st.dpiX)"
            }
            for i in 0..<5 {
                let v = i < st.dpiStages.count ? st.dpiStages[i] : 1600
                txtStages[i].stringValue = "\(v)"
            }
            if st.activeDpiStage >= 1 && st.activeDpiStage <= 5 {
                selectedStageIndex = st.activeDpiStage - 1
            }
            updateStageHighlights()
            if st.thumbButtonsMode >= 1 && st.thumbButtonsMode <= RazerMacHid.buttonPairLabels.count {
                popThumbMode.selectItem(at: st.thumbButtonsMode - 1)
            }
            chkThumbReverse.state = st.thumbButtonsReversed ? .on : .off

            if st.tiltWheelMode >= 1 && st.tiltWheelMode <= RazerMacHid.buttonPairLabels.count {
                popTiltMode.selectItem(at: st.tiltWheelMode - 1)
            }
            chkTiltReverse.state = st.tiltWheelReversed ? .on : .off

            let mins = [1, 2, 3, 5, 10, 15]
            if let mIdx = mins.firstIndex(of: Int((Double(st.idleTimeSeconds) / 60.0).rounded())) {
                popIdleMinutes.selectItem(at: mIdx)
            }
            let pcts = [5, 10, 15, 20, 25, 30]
            if let pIdx = pcts.firstIndex(of: st.lowBatteryThresholdPercent) {
                popLowBatPct.selectItem(at: pIdx)
            }
        }
    }
}

// MARK: - Menu Bar Controller & Event Lifecycle

final class AppDelegate: NSObject, NSApplicationDelegate {
    private var statusItem: NSStatusItem!
    private var refreshTimer: Timer?
    private var dashboardController: DashboardWindowController?
    private var pollInFlight = false

    private let headerItem = NSMenuItem(title: "Razer Pro Click V2", action: nil, keyEquivalent: "")
    private let batteryItem = NSMenuItem(title: "Battery: Reading...", action: nil, keyEquivalent: "")
    private let lastChargedItem = NSMenuItem(title: "Last Charged: --", action: nil, keyEquivalent: "")
    private let detailsItem = NSMenuItem(title: "Poll: -- Hz | ---- DPI", action: nil, keyEquivalent: "")
    private let gameStateItem = NSMenuItem(title: "Game Boost: Standby", action: nil, keyEquivalent: "")

    private var rateMenuItems: [Int: NSMenuItem] = [:]
    private var dpiMenuItems: [Int: NSMenuItem] = [:]
    private var idleMenuItems: [Int: NSMenuItem] = [:]
    private var lowBatMenuItems: [Int: NSMenuItem] = [:]
    private var thumbMenuItems: [Int: NSMenuItem] = [:]
    private var tiltMenuItems: [Int: NSMenuItem] = [:]
    private var refreshMenuItems: [Int: NSMenuItem] = [:]
    private var syncDisplayMenuItem: NSMenuItem!
    private var gameBoostMenuItem: NSMenuItem!
    private var notifyBoostOnMenuItem: NSMenuItem!
    private var notifyBoostOffMenuItem: NSMenuItem!
    private var autoStartMenuItem: NSMenuItem!
    private var startMinMenuItem: NSMenuItem!

    private(set) var currentStatus: RazerDeviceStatus?
    private var lastValidBattery: Int = -1
    private var lastChargedWriteDate: Date = .distantPast
    private var isLowBatteryRgbActive = false

    private(set) var desktopPollingRate: Int = 250
    private(set) var refreshSeconds: Int = 30
    private(set) var autoGameBoostEnabled: Bool = true
    private(set) var notifyGameBoostOn: Bool = true
    private(set) var notifyGameBoostOff: Bool = true
    private(set) var syncWithDisplay: Bool = false
    private(set) var startMinimized: Bool = true
    private(set) var preferredChromaEffect: Int = 1
    private(set) var preferredChromaColor: NSColor = NSColor(srgbRed: 68/255, green: 214/255, blue: 44/255, alpha: 1.0)
    private(set) var preferredChromaBrightness: Int = 100
    private(set) var lowBatRedRgbEnabled: Bool = true
    private(set) var lastChargedTime: String = ""
    private(set) var customGames: Set<String> = []
    private(set) var excludedApps: Set<String> = []
    private(set) var isGameBoostActive: Bool = false
    private(set) var activeGameName: String?

    var displayedBatteryPercent: Int {
        if let st = currentStatus, (st.isAwake || lastValidBattery < 0) {
            return st.batteryPercent
        }
        return max(0, lastValidBattery)
    }

    func applicationDidFinishLaunching(_ notification: Notification) {
        if let appIcon = NSImage(named: "AppIcon") {
            NSApp.applicationIconImage = appIcon
        }
        loadPreferences()

        if syncWithDisplay {
            desktopPollingRate = MacSystemHelper.closestSupportedPollingRate(forDisplayHz: MacSystemHelper.primaryDisplayRefreshRate())
        }

        buildMenuBar()

        DispatchQueue.global(qos: .utility).async {
            _ = RazerMacHid.setPollingRate(self.desktopPollingRate)
            let st = RazerMacHid.getStatus(fullTelemetry: true, previous: nil)
            DispatchQueue.main.async {
                self.applyPolledStatus(st)
            }
        }

        scheduleTimer()

        // Event-driven Game Boost & Display Sync (0% idle CPU)
        NSWorkspace.shared.notificationCenter.addObserver(
            self,
            selector: #selector(onActiveAppChanged(_:)),
            name: NSWorkspace.didActivateApplicationNotification,
            object: nil
        )
        NotificationCenter.default.addObserver(
            self,
            selector: #selector(onScreenParamsChanged),
            name: NSApplication.didChangeScreenParametersNotification,
            object: nil
        )

        let args = CommandLine.arguments
        let forceTray = args.contains("--tray") || args.contains("-tray")
        let forceGui = args.contains("--gui") || args.contains("-gui")
        let shouldOpenGui = forceGui ? true : (forceTray ? false : !startMinimized)
        if shouldOpenGui {
            openDashboard()
        }
    }

    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        openDashboard()
        return true
    }

    private func loadPreferences() {
        let d = UserDefaults.standard
        let pr = d.integer(forKey: "PreferredPollingRate")
        if [125, 250, 500, 1000].contains(pr) { desktopPollingRate = pr }
        let rs = d.integer(forKey: "RefreshSeconds")
        if rs >= 5 { refreshSeconds = rs }
        if d.object(forKey: "AutoGameBoost") != nil { autoGameBoostEnabled = d.bool(forKey: "AutoGameBoost") }
        if d.object(forKey: "NotifyGameBoostOn") != nil { notifyGameBoostOn = d.bool(forKey: "NotifyGameBoostOn") }
        if d.object(forKey: "NotifyGameBoostOff") != nil { notifyGameBoostOff = d.bool(forKey: "NotifyGameBoostOff") }
        if d.object(forKey: "SyncDisplayRefresh") != nil { syncWithDisplay = d.bool(forKey: "SyncDisplayRefresh") }
        if d.object(forKey: "StartMinimized") != nil { startMinimized = d.bool(forKey: "StartMinimized") }
        if d.object(forKey: "ChromaEffect") != nil { preferredChromaEffect = d.integer(forKey: "ChromaEffect") }
        if d.object(forKey: "ChromaBrightness") != nil { preferredChromaBrightness = max(0, min(100, d.integer(forKey: "ChromaBrightness"))) }
        if d.object(forKey: "LowBatRedRgb") != nil { lowBatRedRgbEnabled = d.bool(forKey: "LowBatRedRgb") }
        if let r = d.object(forKey: "ChromaR") as? Double,
           let g = d.object(forKey: "ChromaG") as? Double,
           let b = d.object(forKey: "ChromaB") as? Double {
            preferredChromaColor = NSColor(srgbRed: r, green: g, blue: b, alpha: 1.0)
        }
        lastChargedTime = d.string(forKey: "LastChargedTime") ?? ""
        if let arr = d.stringArray(forKey: "CustomGames") {
            customGames = Set(arr)
        }
        if let exArr = d.stringArray(forKey: "ExcludedApps") {
            excludedApps = Set(exArr)
        }
    }

    private func savePreferences() {
        let d = UserDefaults.standard
        d.set(desktopPollingRate, forKey: "PreferredPollingRate")
        d.set(refreshSeconds, forKey: "RefreshSeconds")
        d.set(autoGameBoostEnabled, forKey: "AutoGameBoost")
        d.set(notifyGameBoostOn, forKey: "NotifyGameBoostOn")
        d.set(notifyGameBoostOff, forKey: "NotifyGameBoostOff")
        d.set(syncWithDisplay, forKey: "SyncDisplayRefresh")
        d.set(startMinimized, forKey: "StartMinimized")
        d.set(preferredChromaEffect, forKey: "ChromaEffect")
        d.set(preferredChromaBrightness, forKey: "ChromaBrightness")
        d.set(lowBatRedRgbEnabled, forKey: "LowBatRedRgb")
        let srgb = preferredChromaColor.usingColorSpace(.sRGB) ?? preferredChromaColor
        d.set(Double(srgb.redComponent), forKey: "ChromaR")
        d.set(Double(srgb.greenComponent), forKey: "ChromaG")
        d.set(Double(srgb.blueComponent), forKey: "ChromaB")
        if !lastChargedTime.isEmpty {
            d.set(lastChargedTime, forKey: "LastChargedTime")
        }
        d.set(Array(customGames), forKey: "CustomGames")
        d.set(Array(excludedApps), forKey: "ExcludedApps")
    }

    private func scheduleTimer() {
        refreshTimer?.invalidate()
        refreshTimer = Timer.scheduledTimer(withTimeInterval: TimeInterval(max(5, refreshSeconds)), repeats: true) { [weak self] _ in
            self?.triggerAsyncBackgroundPoll()
        }
    }

    private func buildMenuBar() {
        statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        if let baseIcon = NSImage(named: "AppIcon"), let menuIcon = baseIcon.copy() as? NSImage {
            menuIcon.size = NSSize(width: 18, height: 18)
            statusItem.button?.image = menuIcon
            statusItem.button?.imagePosition = .imageLeading
            statusItem.button?.title = " --%"
        } else {
            statusItem.button?.title = "🖱 --%"
        }

        let menu = NSMenu()
        let openItem = NSMenuItem(title: "Open Control Center...", action: #selector(openDashboard), keyEquivalent: "o")
        openItem.target = self
        menu.addItem(openItem)
        menu.addItem(.separator())

        for info in [headerItem, batteryItem, lastChargedItem, detailsItem, gameStateItem] {
            info.isEnabled = false
            menu.addItem(info)
        }
        menu.addItem(.separator())

        // Polling Rate submenu
        let pollMenu = NSMenu()
        let dispHz = MacSystemHelper.primaryDisplayRefreshRate()
        let syncHz = MacSystemHelper.closestSupportedPollingRate(forDisplayHz: dispHz)
        syncDisplayMenuItem = NSMenuItem(title: "Match Display Refresh (\(dispHz) Hz → \(syncHz) Hz)", action: #selector(toggleSyncDisplay), keyEquivalent: "")
        syncDisplayMenuItem.target = self
        pollMenu.addItem(syncDisplayMenuItem)
        pollMenu.addItem(.separator())
        for hz in [125, 250, 500, 1000] {
            let it = NSMenuItem(title: hz == 250 ? "250 Hz (4ms - Recommended)" : "\(hz) Hz (\(1000/hz)ms)", action: #selector(menuSetPoll(_:)), keyEquivalent: "")
            it.tag = hz
            it.target = self
            pollMenu.addItem(it)
            rateMenuItems[hz] = it
        }
        let pollRoot = NSMenuItem(title: "Polling Rate", action: nil, keyEquivalent: "")
        menu.setSubmenu(pollMenu, for: pollRoot)
        menu.addItem(pollRoot)

        // Game Boost submenu
        let gameMenu = NSMenu()
        gameBoostMenuItem = NSMenuItem(title: "Auto-Maximize to 1000 Hz When Any Game Launches", action: #selector(toggleGameBoost), keyEquivalent: "")
        gameBoostMenuItem.target = self
        gameMenu.addItem(gameBoostMenuItem)

        notifyBoostOnMenuItem = NSMenuItem(title: "Notify When Game Boost Activates", action: #selector(toggleNotifyBoostOn), keyEquivalent: "")
        notifyBoostOnMenuItem.target = self
        notifyBoostOnMenuItem.state = notifyGameBoostOn ? .on : .off
        gameMenu.addItem(notifyBoostOnMenuItem)

        notifyBoostOffMenuItem = NSMenuItem(title: "Notify When Game Boost Disables", action: #selector(toggleNotifyBoostOff), keyEquivalent: "")
        notifyBoostOffMenuItem.target = self
        notifyBoostOffMenuItem.state = notifyGameBoostOff ? .on : .off
        gameMenu.addItem(notifyBoostOffMenuItem)

        let gameRoot = NSMenuItem(title: "Gaming Activity Boost (Auto 1000 Hz)", action: nil, keyEquivalent: "")
        menu.setSubmenu(gameMenu, for: gameRoot)
        menu.addItem(gameRoot)

        // DPI submenu
        let dpiMenu = NSMenu()
        for dpi in [400, 800, 1200, 1600, 2400, 2600, 3200, 6400] {
            let it = NSMenuItem(title: "\(dpi) DPI", action: #selector(menuSetDpi(_:)), keyEquivalent: "")
            it.tag = dpi
            it.target = self
            dpiMenu.addItem(it)
            dpiMenuItems[dpi] = it
        }
        let dpiRoot = NSMenuItem(title: "DPI Sensitivity", action: nil, keyEquivalent: "")
        menu.setSubmenu(dpiMenu, for: dpiRoot)
        menu.addItem(dpiRoot)

        // Idle Sleep submenu
        let idleMenu = NSMenu()
        for mins in [1, 2, 3, 5, 10, 15] {
            let secs = mins * 60
            let it = NSMenuItem(title: mins == 1 ? "1 Minute" : "\(mins) Minutes", action: #selector(menuSetIdle(_:)), keyEquivalent: "")
            it.tag = secs
            it.target = self
            idleMenu.addItem(it)
            idleMenuItems[secs] = it
        }
        let idleRoot = NSMenuItem(title: "Sleep Timeout (Idle)", action: nil, keyEquivalent: "")
        menu.setSubmenu(idleMenu, for: idleRoot)
        menu.addItem(idleRoot)

        // Low Battery Threshold submenu
        let lowMenu = NSMenu()
        for pct in [5, 10, 15, 20, 25, 30] {
            let it = NSMenuItem(title: "\(pct)%", action: #selector(menuSetLowBat(_:)), keyEquivalent: "")
            it.tag = pct
            it.target = self
            lowMenu.addItem(it)
            lowBatMenuItems[pct] = it
        }
        let lowRoot = NSMenuItem(title: "Low Battery Threshold", action: nil, keyEquivalent: "")
        menu.setSubmenu(lowMenu, for: lowRoot)
        menu.addItem(lowRoot)

        // Thumb Side Buttons submenu
        let thumbMenu = NSMenu()
        for (i, lbl) in RazerMacHid.buttonPairLabels.enumerated() {
            let it = NSMenuItem(title: lbl, action: #selector(menuSetThumb(_:)), keyEquivalent: "")
            it.tag = i + 1
            it.target = self
            thumbMenu.addItem(it)
            thumbMenuItems[i + 1] = it
        }
        let thumbRoot = NSMenuItem(title: "Thumb Side Buttons (Buttons 4 & 5)", action: nil, keyEquivalent: "")
        menu.setSubmenu(thumbMenu, for: thumbRoot)
        menu.addItem(thumbRoot)

        // Tilt Wheel submenu
        let tiltMenu = NSMenu()
        for (i, lbl) in RazerMacHid.buttonPairLabels.enumerated() {
            let it = NSMenuItem(title: lbl, action: #selector(menuSetTilt(_:)), keyEquivalent: "")
            it.tag = i + 1
            it.target = self
            tiltMenu.addItem(it)
            tiltMenuItems[i + 1] = it
        }
        let tiltRoot = NSMenuItem(title: "Wheel Tilt Buttons (Left & Right Tilt)", action: nil, keyEquivalent: "")
        menu.setSubmenu(tiltMenu, for: tiltRoot)
        menu.addItem(tiltRoot)

        menu.addItem(.separator())

        // Menu Bar Settings submenu
        let settingsMenu = NSMenu()
        let refMenu = NSMenu()
        for sec in [10, 30, 60, 300] {
            let title = sec < 60 ? "\(sec) Seconds" : (sec == 60 ? "1 Minute" : "\(sec / 60) Minutes")
            let it = NSMenuItem(title: title, action: #selector(menuSetRefresh(_:)), keyEquivalent: "")
            it.tag = sec
            it.target = self
            it.state = (sec == refreshSeconds) ? .on : .off
            refMenu.addItem(it)
            refreshMenuItems[sec] = it
        }
        let refRoot = NSMenuItem(title: "Battery Refresh Interval", action: nil, keyEquivalent: "")
        settingsMenu.setSubmenu(refMenu, for: refRoot)
        settingsMenu.addItem(refRoot)

        autoStartMenuItem = NSMenuItem(title: "Start Automatically at Login", action: #selector(toggleAutoStart), keyEquivalent: "")
        autoStartMenuItem.target = self
        settingsMenu.addItem(autoStartMenuItem)

        startMinMenuItem = NSMenuItem(title: "Start Minimized (Menu Bar Only)", action: #selector(toggleStartMin), keyEquivalent: "")
        startMinMenuItem.target = self
        settingsMenu.addItem(startMinMenuItem)

        let settingsRoot = NSMenuItem(title: "Menu Bar Settings", action: nil, keyEquivalent: "")
        menu.setSubmenu(settingsMenu, for: settingsRoot)
        menu.addItem(settingsRoot)

        let refreshNow = NSMenuItem(title: "Refresh Status Now", action: #selector(onMenuRefreshNow), keyEquivalent: "r")
        refreshNow.target = self
        menu.addItem(refreshNow)

        menu.addItem(.separator())
        menu.addItem(NSMenuItem(title: "Quit", action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q"))

        statusItem.menu = menu
    }

    @objc func openDashboard() {
        if dashboardController == nil {
            forceRefreshSync(fullTelemetry: true)
            dashboardController = DashboardWindowController(app: self)
        } else {
            dashboardController?.refreshFromContext(forceReload: true)
        }
        NSApp.activate(ignoringOtherApps: true)
        dashboardController?.showWindow(nil)
        dashboardController?.window?.makeKeyAndOrderFront(nil)
    }

    func onDashboardClosed() {
        dashboardController = nil
    }

    func forceRefreshSync(fullTelemetry: Bool) {
        evaluateGameAndDisplay(app: NSWorkspace.shared.frontmostApplication, checkDisplay: true)
        let st = RazerMacHid.getStatus(fullTelemetry: fullTelemetry, previous: currentStatus)
        applyPolledStatus(st)
    }

    private func triggerAsyncBackgroundPoll() {
        guard !pollInFlight else { return }
        pollInFlight = true
        let guiOpen = (dashboardController?.window?.isVisible == true)
        let prev = currentStatus?.clone()

        DispatchQueue.global(qos: .utility).async {
            let st = RazerMacHid.getStatus(fullTelemetry: guiOpen, previous: prev)
            DispatchQueue.main.async {
                self.pollInFlight = false
                self.applyPolledStatus(st)
            }
        }
    }

    @objc private func onActiveAppChanged(_ note: Notification) {
        let app = (note.userInfo?[NSWorkspace.applicationUserInfoKey] as? NSRunningApplication) ?? NSWorkspace.shared.frontmostApplication
        evaluateGameAndDisplay(app: app, checkDisplay: false)
    }

    @objc private func onScreenParamsChanged() {
        evaluateGameAndDisplay(app: NSWorkspace.shared.frontmostApplication, checkDisplay: true)
    }

    private func applyPollingRateAsync(_ hz: Int) {
        DispatchQueue.global(qos: .utility).async {
            if let v = RazerMacHid.setPollingRate(hz) {
                DispatchQueue.main.async {
                    self.currentStatus?.pollingRateHz = v
                    self.applyPolledStatus(self.currentStatus)
                }
            }
        }
    }

    private func showGameBoostToast(activated: Bool, gameName: String?) {
        if activated && !notifyGameBoostOn { return }
        if !activated && !notifyGameBoostOff { return }
        if activated {
            GameBoostToastBanner.show(title: "Game Boost ON • 1000 Hz", subtitle: "Active game: \(gameName ?? "Game")", activated: true)
        } else {
            GameBoostToastBanner.show(title: "Game Boost OFF • \(desktopPollingRate) Hz", subtitle: "Restored desktop polling rate", activated: false)
        }
    }

    private func evaluateGameAndDisplay(app: NSRunningApplication?, checkDisplay: Bool) {
        if checkDisplay && syncWithDisplay && !isGameBoostActive {
            let dispHz = MacSystemHelper.primaryDisplayRefreshRate()
            let target = MacSystemHelper.closestSupportedPollingRate(forDisplayHz: dispHz)
            if target != desktopPollingRate {
                desktopPollingRate = target
                applyPollingRateAsync(desktopPollingRate)
            }
        }

        if !autoGameBoostEnabled {
            if isGameBoostActive {
                isGameBoostActive = false
                activeGameName = nil
                applyPollingRateAsync(desktopPollingRate)
                showGameBoostToast(activated: false, gameName: nil)
            }
            return
        }

        if let detected = MacGameDetector.detectActiveGame(app: app, customGames: customGames, excludedApps: excludedApps) {
            if !isGameBoostActive {
                isGameBoostActive = true
                activeGameName = detected
                applyPollingRateAsync(1000)
                showGameBoostToast(activated: true, gameName: detected)
            } else {
                activeGameName = detected
                gameStateItem.title = "Game Boost: ACTIVE (1000 Hz - \(detected))"
            }
        } else if isGameBoostActive {
            isGameBoostActive = false
            activeGameName = nil
            applyPollingRateAsync(desktopPollingRate)
            showGameBoostToast(activated: false, gameName: nil)
        }
    }

    func setCustomGames(_ games: Set<String>) {
        customGames = games
        savePreferences()
        evaluateGameAndDisplay(app: NSWorkspace.shared.frontmostApplication, checkDisplay: false)
    }

    func setExcludedApps(_ apps: Set<String>) {
        excludedApps = apps
        savePreferences()
        evaluateGameAndDisplay(app: NSWorkspace.shared.frontmostApplication, checkDisplay: false)
    }

    func setGameBoostNotifications(notifyOn: Bool, notifyOff: Bool) {
        notifyGameBoostOn = notifyOn
        notifyGameBoostOff = notifyOff
        notifyBoostOnMenuItem?.state = notifyOn ? .on : .off
        notifyBoostOffMenuItem?.state = notifyOff ? .on : .off
        savePreferences()
    }

    func setDesktopPollingRate(_ hz: Int, refresh: Bool = true) {
        syncWithDisplay = false
        desktopPollingRate = hz
        savePreferences()
        if !isGameBoostActive {
            applyPollingRateAsync(hz)
        } else if refresh {
            applyPolledStatus(currentStatus)
        }
    }

    func setSyncWithDisplay(_ enabled: Bool, refresh: Bool = true) {
        syncWithDisplay = enabled
        if enabled {
            desktopPollingRate = MacSystemHelper.closestSupportedPollingRate(forDisplayHz: MacSystemHelper.primaryDisplayRefreshRate())
            savePreferences()
            if !isGameBoostActive {
                applyPollingRateAsync(desktopPollingRate)
            }
        } else {
            savePreferences()
        }
        if refresh { applyPolledStatus(currentStatus) }
    }

    func setGameBoost(_ enabled: Bool, refresh: Bool = true) {
        autoGameBoostEnabled = enabled
        savePreferences()
        evaluateGameAndDisplay(app: NSWorkspace.shared.frontmostApplication, checkDisplay: false)
        if refresh { applyPolledStatus(currentStatus) }
    }

    func setPreferredChroma(effect: Int, color: NSColor, brightness: Int) {
        preferredChromaEffect = effect
        preferredChromaColor = color
        preferredChromaBrightness = max(0, min(100, brightness))
        isLowBatteryRgbActive = false
        savePreferences()
    }

    func setLowBatRedRgb(_ enabled: Bool) {
        lowBatRedRgbEnabled = enabled
        if !enabled && isLowBatteryRgbActive {
            isLowBatteryRgbActive = false
            let b = UInt8((Double(preferredChromaBrightness) / 100.0 * 255.0).rounded())
            let eff = preferredChromaEffect
            let col = preferredChromaColor
            DispatchQueue.global(qos: .utility).async {
                _ = RazerMacHid.setChromaLighting(mode: eff, color: col, brightness: b)
            }
        }
        savePreferences()
    }

    func setAutoStart(_ enabled: Bool) {
        LaunchAtLoginManager.setEnabled(enabled, startMinimized: startMinimized)
        autoStartMenuItem.state = LaunchAtLoginManager.isEnabled ? .on : .off
    }

    func setStartMinimized(_ enabled: Bool) {
        startMinimized = enabled
        startMinMenuItem.state = enabled ? .on : .off
        savePreferences()
        if LaunchAtLoginManager.isEnabled {
            LaunchAtLoginManager.setEnabled(true, startMinimized: startMinimized)
        }
    }

    func setRefreshInterval(_ sec: Int) {
        refreshSeconds = sec
        for (k, it) in refreshMenuItems { it.state = (k == sec) ? .on : .off }
        savePreferences()
        scheduleTimer()
    }

    @objc private func toggleSyncDisplay() { setSyncWithDisplay(!syncWithDisplay) }
    @objc private func toggleGameBoost() { setGameBoost(!autoGameBoostEnabled) }
    @objc private func toggleNotifyBoostOn() { setGameBoostNotifications(notifyOn: !notifyGameBoostOn, notifyOff: notifyGameBoostOff) }
    @objc private func toggleNotifyBoostOff() { setGameBoostNotifications(notifyOn: notifyGameBoostOn, notifyOff: !notifyGameBoostOff) }
    @objc private func toggleAutoStart() { setAutoStart(!LaunchAtLoginManager.isEnabled) }
    @objc private func toggleStartMin() { setStartMinimized(!startMinimized) }
    @objc private func onMenuRefreshNow() { triggerAsyncBackgroundPoll() }

    @objc private func menuSetPoll(_ sender: NSMenuItem) { setDesktopPollingRate(sender.tag) }
    @objc private func menuSetRefresh(_ sender: NSMenuItem) { setRefreshInterval(sender.tag) }

    @objc private func menuSetDpi(_ sender: NSMenuItem) {
        let d = sender.tag
        DispatchQueue.global(qos: .utility).async {
            if RazerMacHid.setDpi(d) {
                DispatchQueue.main.async { self.triggerAsyncBackgroundPoll() }
            }
        }
    }

    @objc private func menuSetIdle(_ sender: NSMenuItem) {
        let s = sender.tag
        DispatchQueue.global(qos: .utility).async {
            if RazerMacHid.setIdleTime(seconds: s) {
                DispatchQueue.main.async {
                    self.currentStatus?.idleTimeSeconds = s
                    self.applyPolledStatus(self.currentStatus)
                }
            }
        }
    }

    @objc private func menuSetLowBat(_ sender: NSMenuItem) {
        let p = sender.tag
        DispatchQueue.global(qos: .utility).async {
            if RazerMacHid.setLowBatteryThreshold(percent: p) {
                DispatchQueue.main.async {
                    self.currentStatus?.lowBatteryThresholdPercent = p
                    self.applyPolledStatus(self.currentStatus)
                }
            }
        }
    }

    @objc private func menuSetThumb(_ sender: NSMenuItem) {
        let m = sender.tag
        let rev = currentStatus?.thumbButtonsReversed ?? false
        DispatchQueue.global(qos: .utility).async {
            if RazerMacHid.setButtonPairMode(isThumbSidePair: true, mode: m, reversed: rev) {
                DispatchQueue.main.async {
                    self.currentStatus?.thumbButtonsMode = m
                    self.applyPolledStatus(self.currentStatus)
                }
            }
        }
    }

    @objc private func menuSetTilt(_ sender: NSMenuItem) {
        let m = sender.tag
        let rev = currentStatus?.tiltWheelReversed ?? false
        DispatchQueue.global(qos: .utility).async {
            if RazerMacHid.setButtonPairMode(isThumbSidePair: false, mode: m, reversed: rev) {
                DispatchQueue.main.async {
                    self.currentStatus?.tiltWheelMode = m
                    self.applyPolledStatus(self.currentStatus)
                }
            }
        }
    }

    func applyPolledStatus(_ st: RazerDeviceStatus?) {
        let prevPid = currentStatus?.productId ?? 0
        currentStatus = st

        if let st = st, !st.isBluetooth, prevPid != 0, st.productId != prevPid {
            applyPollingRateAsync(isGameBoostActive ? 1000 : desktopPollingRate)
        }

        syncDisplayMenuItem.state = syncWithDisplay ? .on : .off
        gameBoostMenuItem.state = autoGameBoostEnabled ? .on : .off
        autoStartMenuItem.state = LaunchAtLoginManager.isEnabled ? .on : .off
        startMinMenuItem.state = startMinimized ? .on : .off

        if !autoGameBoostEnabled {
            gameStateItem.title = "Game Boost: Disabled"
        } else if isGameBoostActive, let g = activeGameName {
            gameStateItem.title = "Game Boost: ACTIVE (1000 Hz - \(g))"
        } else {
            gameStateItem.title = "Game Boost: Standby (Desktop \(desktopPollingRate) Hz -> Game 1000 Hz)"
        }

        guard let st = st else {
            statusItem.button?.title = statusItem.button?.image != nil ? " --" : "🖱 --"
            headerItem.title = "Razer Pro Click V2 (Disconnected)"
            batteryItem.title = "Battery: --"
            detailsItem.title = "Connect receiver, USB-C, or Bluetooth"
            dashboardController?.refreshFromContext(forceReload: false)
            return
        }

        if st.isAwake && st.batteryRaw > 0 {
            if !st.isCharging && lastValidBattery > 0 && st.batteryPercent > lastValidBattery {
                if (st.batteryPercent - lastValidBattery) <= 1 {
                    st.batteryPercent = lastValidBattery
                } else {
                    lastValidBattery = st.batteryPercent
                }
            } else {
                lastValidBattery = st.batteryPercent
            }
        }
        let shownPct = (st.isAwake || lastValidBattery < 0) ? st.batteryPercent : lastValidBattery

        if st.isAwake && st.isCharging {
            let now = Date()
            if now.timeIntervalSince(lastChargedWriteDate) >= 60 {
                let df = DateFormatter()
                df.dateFormat = "yyyy-MM-dd HH:mm"
                lastChargedTime = df.string(from: now)
                lastChargedWriteDate = now
                savePreferences()
            }
        }

        if lowBatRedRgbEnabled && !st.isBluetooth && st.isAwake && st.batteryRaw > 0 && st.lowBatteryThresholdPercent > 0 {
            if !st.isCharging && shownPct <= st.lowBatteryThresholdPercent {
                if !isLowBatteryRgbActive {
                    isLowBatteryRgbActive = true
                    DispatchQueue.global(qos: .utility).async {
                        _ = RazerMacHid.setChromaLighting(mode: 3, color: .red, brightness: 255)
                    }
                }
            } else if isLowBatteryRgbActive {
                isLowBatteryRgbActive = false
                let eff = preferredChromaEffect
                let col = preferredChromaColor
                let b = UInt8((Double(preferredChromaBrightness) / 100.0 * 255.0).rounded())
                DispatchQueue.global(qos: .utility).async {
                    _ = RazerMacHid.setChromaLighting(mode: eff, color: col, brightness: b)
                }
            }
        }

        let chgStr = st.isCharging ? "Charging" : "Discharging"
        let batStr: String
        if st.isBluetooth {
            batStr = "\(shownPct)% (Bluetooth LE)"
        } else if !st.isAwake && st.batteryRaw == 0 {
            batStr = lastValidBattery > 0 ? "\(lastValidBattery)% (Sleeping)" : "Sleeping"
        } else {
            batStr = "\(shownPct)% (\(chgStr), raw \(st.batteryRaw)/255)"
        }

        let idleMins = Int((Double(st.idleTimeSeconds) / 60.0).rounded())
        headerItem.title = "\(st.deviceName) [\(st.connectionMode)]"
        batteryItem.title = "Battery: \(batStr)  (FW \(st.firmwareVersion))"
        lastChargedItem.title = "Last Charged: \(lastChargedTime.isEmpty ? "--" : lastChargedTime)"
        detailsItem.title = "Poll: \(st.pollingRateHz) Hz | \(st.dpiX) DPI | Sleep: \(idleMins)m"

        let bolt = st.isCharging ? "⚡" : ""
        let boostBadge = isGameBoostActive ? "🔥" : ""
        let prefix = statusItem.button?.image != nil ? " " : "🖱 "
        if !st.isAwake && lastValidBattery < 0 {
            statusItem.button?.title = "\(prefix)Zz"
        } else {
            statusItem.button?.title = "\(prefix)\(shownPct)%\(bolt)\(boostBadge)"
        }

        for (k, it) in rateMenuItems { it.state = (k == st.pollingRateHz) ? .on : .off }
        for (k, it) in dpiMenuItems { it.state = (k == st.dpiX) ? .on : .off }
        for (k, it) in idleMenuItems { it.state = (k == st.idleTimeSeconds) ? .on : .off }
        for (k, it) in lowBatMenuItems { it.state = (k == st.lowBatteryThresholdPercent) ? .on : .off }
        for (k, it) in thumbMenuItems { it.state = (k == st.thumbButtonsMode) ? .on : .off }
        for (k, it) in tiltMenuItems { it.state = (k == st.tiltWheelMode) ? .on : .off }

        dashboardController?.refreshFromContext(forceReload: false)
    }
}

let app = NSApplication.shared
app.setActivationPolicy(.accessory)
let delegate = AppDelegate()
app.delegate = delegate
app.run()
