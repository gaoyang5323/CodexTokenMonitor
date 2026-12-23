import Cocoa

let defaults = ["text": 0xB475FF, "border": 0x0285FF]
func rgb(_ value: Int) -> NSColor {
    NSColor(srgbRed: CGFloat((value >> 16) & 255)/255, green: CGFloat((value >> 8) & 255)/255,
            blue: CGFloat(value & 255)/255, alpha: 1)
}
func packed(_ color: NSColor) -> Int? {
    guard let c = color.usingColorSpace(.sRGB) else { return nil }
    func byte(_ n: CGFloat) -> Int { Int(min(255,max(0,(n*255).rounded()))) }
    return (byte(c.redComponent) << 16) | (byte(c.greenComponent) << 8) | byte(c.blueComponent)
}
func frameFor(_ rect: CGRect, top: CGFloat) -> CGRect {
    CGRect(x: rect.minX, y: top-rect.minY-40, width: rect.width, height: 40)
}

final class Controller: NSObject, NSApplicationDelegate {
    let panel = NSPanel(contentRect: .zero, styleMask: [.borderless,.nonactivatingPanel],
                        backing: .buffered, defer: false)
    let label = NSTextField(labelWithString: Sample().label)
    let status = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
    let reader = LogReader()
    let queue = DispatchQueue(label:"monitor.logs", qos:.utility)
    let prefs = UserDefaults.standard
    var key = "text"
    var nextRead = Date.distantPast
    var busy = false
    var target: NSRunningApplication?
    var lastCheck = Date.distantPast
    let launched = Date()
    var previouslyAttached = false
    var bundle: URL? {
        if let app = NSWorkspace.shared.urlForApplication(withBundleIdentifier:"com.openai.codex") { return app }
        for folder in [URL(fileURLWithPath:"/Applications"),FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Applications")] {
            let app = folder.appendingPathComponent("Codex.app")
            if FileManager.default.fileExists(atPath: app.path) { return app }
        }
        return nil
    }
    func applicationDidFinishLaunching(_ notification: Notification) {
        prefs.register(defaults:defaults)
        status.button?.image = NSImage(systemSymbolName:"speedometer",accessibilityDescription:"Codex Token Monitor")
        let menu = NSMenu()
        for (title,action) in [("文字颜色…",#selector(textColor)),("边框颜色…",#selector(borderColor)),
                               ("恢复默认颜色",#selector(reset)),("退出速率条",#selector(quit))] {
            menu.addItem(withTitle:title,action:action,keyEquivalent:"").target = self
        }
        status.menu = menu
        panel.backgroundColor = .clear
        panel.isOpaque = false
        panel.hasShadow = false
        panel.ignoresMouseEvents = true
        panel.hidesOnDeactivate = false
        panel.level = .floating
        panel.collectionBehavior = [.canJoinAllSpaces,.fullScreenAuxiliary,.ignoresCycle]
        let view = panel.contentView!
        view.wantsLayer = true
        label.font = NSFont.monospacedDigitSystemFont(ofSize:13,weight:.semibold)
        label.translatesAutoresizingMaskIntoConstraints = false
        view.addSubview(label)
        NSLayoutConstraint.activate([label.centerXAnchor.constraint(equalTo:view.centerXAnchor),
                                     label.centerYAnchor.constraint(equalTo:view.centerYAnchor)])
        apply()
        if !CommandLine.arguments.contains("--attach"), let url = bundle {
            NSWorkspace.shared.openApplication(at:url,configuration:NSWorkspace.OpenConfiguration(),completionHandler:nil)
        }
        Timer.scheduledTimer(withTimeInterval:1.0/60,repeats:true) { [weak self] _ in self?.tick() }
    }
    func apply() {
        label.textColor = rgb(prefs.integer(forKey:"text"))
        panel.contentView?.layer?.borderColor = rgb(prefs.integer(forKey:"border")).cgColor
    }
    @objc func textColor() { choose("text") }
    @objc func borderColor() { choose("border") }
    @objc func reset() {
        NSColorPanel.shared.orderOut(nil)
        for k in defaults.keys { prefs.removeObject(forKey:k) }
        apply()
    }
    @objc func quit() { NSApp.terminate(nil) }
    func choose(_ setting:String) {
        key = setting
        let picker = NSColorPanel.shared
        picker.setTarget(nil)
        picker.showsAlpha = false
        picker.color = rgb(prefs.integer(forKey:key))
        picker.setTarget(self)
        picker.setAction(#selector(changed(_:)))
        NSApp.activate(ignoringOtherApps:true)
        picker.makeKeyAndOrderFront(nil)
    }
    @objc func changed(_ picker:NSColorPanel) {
        if let value = packed(picker.color) { prefs.set(value,forKey:key); apply() }
    }
    func tick() {
        let now = Date()
        if now >= lastCheck {
            lastCheck = now.addingTimeInterval(1)
            target = NSWorkspace.shared.runningApplications.first {
                $0.bundleIdentifier == "com.openai.codex" || $0.bundleURL?.lastPathComponent == "Codex.app"
            }
            if target != nil { previouslyAttached = true }
            else if previouslyAttached || now.timeIntervalSince(launched)>45 { quit(); return }
        }
        guard let app = target, app.isActive, let screen = NSScreen.screens.first,
              let windows = CGWindowListCopyWindowInfo([.optionOnScreenOnly,.excludeDesktopElements], kCGNullWindowID) as? [Object],
              let window = windows.first(where: { $0["kCGWindowOwnerPID"] as? Int == Int(app.processIdentifier)
                && $0["kCGWindowLayer"] as? Int == 0 }),
              let bounds = window["kCGWindowBounds"] as? [String:Any],
              let rect = CGRect(dictionaryRepresentation:bounds as CFDictionary),
              rect.width >= 640, rect.height >= 320 else {
            if panel.isVisible { panel.orderOut(nil) }
            return
        }
        let frame = frameFor(rect,top:screen.frame.maxY)
        if panel.frame != frame { panel.setFrame(frame,display:true) }
        let width = 1/panel.backingScaleFactor
        if panel.contentView?.layer?.borderWidth != width { panel.contentView?.layer?.borderWidth = width }
        if !panel.isVisible { panel.orderFrontRegardless() }
        if !busy && now >= nextRead {
            busy = true
            nextRead = now.addingTimeInterval(1)
            queue.async {
                let value = self.reader.latest()
                DispatchQueue.main.async { self.label.stringValue = value; self.busy = false }
            }
        }
    }
}

if CommandLine.arguments.contains("--test") {
    precondition(packed(rgb(0x0285FF)) == 0x0285FF)
    precondition(frameFor(CGRect(x:-10,y:120,width:900,height:640),top:1080).origin.y == 920)
    let log = Session()
    func feed(_ json:String) { log.parse(Data(json.utf8)) }
    feed(#"{"type":"session_meta","payload":{"originator":"Codex Desktop","source":"vscode"}}"#)
    let start = #"{"timestamp":"2026-01-01T00:00:00Z","type":"event_msg","payload":{"type":"task_started"}}"#
    let count = #"{"timestamp":"2026-01-01T00:00:01Z","type":"event_msg","payload":{"type":"token_count","info":{"total_token_usage":{"output_tokens":1370},"last_token_usage":{"output_tokens":1370}}}}"#
    feed(start); feed(count); feed(count)
    feed(#"{"timestamp":"2026-01-01T00:00:20Z","type":"event_msg","payload":{"type":"task_complete","duration_ms":20000,"time_to_first_token_ms":1800}}"#)
    precondition(log.sample.label.contains("68.5") && log.sample.first == 1.8)
    feed(start)
    precondition(log.sample.output == 0 && log.sample.first == 1.8)
    print("Geometry, colors and metrics passed")
    exit(0)
}
let application = NSApplication.shared
let controller = Controller()
application.setActivationPolicy(.accessory)
application.delegate = controller
application.run()
