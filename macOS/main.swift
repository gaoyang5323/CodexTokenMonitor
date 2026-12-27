import Cocoa
import ServiceManagement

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

func menuIcon(_ color: NSColor) -> NSImage? {
    guard let url = Bundle.main.url(forResource:"PulseTemplate", withExtension:"png"),
          let image = NSImage(contentsOf:url) else { return nil }
    let icon = NSImage(size:NSSize(width:18,height:18), flipped:false) { rect in
        let tile = NSBezierPath(roundedRect:rect,xRadius:5,yRadius:5)
        color.setFill()
        tile.fill()
        NSColor.black.withAlphaComponent(0.24).setFill()
        tile.fill()
        image.draw(in:rect.insetBy(dx:1,dy:1))
        return true
    }
    icon.accessibilityDescription = "Codex Token Monitor"
    return icon
}

struct Host {
    let id: Int
    let rect: CGRect
    let above: Int?
}
func hosts(_ windows: [Object], pid: Int) -> [Host] {
    var result = [Host]()
    var above: Int?
    for w in windows {
        guard w["kCGWindowLayer"] as? Int == 0, let id = w["kCGWindowNumber"] as? Int else { continue }
        defer { above = id }
        guard w["kCGWindowOwnerPID"] as? Int == pid,
              let bounds = w["kCGWindowBounds"] as? [String:Any],
              let rect = CGRect(dictionaryRepresentation:bounds as CFDictionary),
              rect.width >= 640, rect.height >= 320 else { continue }
        result.append(Host(id:id,rect:rect,above:above))
    }
    return result
}

// Created and updated by the controller's main run loop, never by the log queue.
final class Overlay {
    let badge = RestBadge()
    let panel = NSPanel(contentRect: .zero, styleMask: [.borderless,.nonactivatingPanel],
                        backing: .buffered, defer: false)
    let label = NSTextField(labelWithString: Sample().label)
    let quote = NSTextField(labelWithString:"")
    var active = false
    init() {
        panel.backgroundColor = .clear
        panel.isOpaque = false
        panel.hasShadow = false
        panel.ignoresMouseEvents = true
        panel.hidesOnDeactivate = false
        panel.level = .normal
        panel.isReleasedWhenClosed = false
        panel.collectionBehavior = [.canJoinAllSpaces,.fullScreenAuxiliary,.ignoresCycle]
        let view = panel.contentView!
        view.wantsLayer = true
        label.font = NSFont.monospacedDigitSystemFont(ofSize:13,weight:.semibold)
        quote.font = NSFont.systemFont(ofSize:13,weight:.medium)
        for field in [label,quote] {
            field.lineBreakMode = .byTruncatingTail
            field.usesSingleLineMode = true
            view.addSubview(field)
        }
    }
    func display(_ sample:Sample,_ settings:ToolbarSettings) {
        let text = NSMutableAttributedString(string:sample.metrics(settings),attributes:[
            .font:label.font ?? NSFont.systemFont(ofSize:13),
            .foregroundColor:label.textColor ?? .labelColor
        ])
        for (key,symbol,description) in [("个人","clock.arrow.circlepath","个人额度恢复"),
                                         ("官方","megaphone","官方重置预告")] {
            let range = (text.string as NSString).range(of:key)
            guard range.location != NSNotFound,
                  let image = NSImage(systemSymbolName:symbol,accessibilityDescription:description)?
                    .withSymbolConfiguration(NSImage.SymbolConfiguration(pointSize:13,weight:.medium)) else { continue }
            let icon = NSTextAttachment()
            icon.image = image
            icon.bounds = NSRect(x:0,y:-3,width:16,height:16)
            text.replaceCharacters(in:range,with:NSAttributedString(attachment:icon))
        }
        label.attributedStringValue = text
        quote.stringValue = settings.shown[4] ? settings.motto : ""
        let frames = settings.layout(width:panel.frame.width,
            metrics:label.stringValue.isEmpty ? 0 : ceil(label.intrinsicContentSize.width),
            quote:quote.stringValue.isEmpty ? 0 : ceil(quote.intrinsicContentSize.width))
        label.frame = frames.0
        quote.frame = frames.1
        quote.isHidden = frames.1.width == 0
    }
    func style(_ prefs: UserDefaults) {
        label.textColor = rgb(prefs.integer(forKey:"text"))
        quote.textColor = label.textColor
        let color = rgb(prefs.integer(forKey:"border")).withAlphaComponent(active ? 1 : 0.55)
        panel.contentView?.layer?.borderColor = color.cgColor
    }
    func sync(_ host: Host, top: CGFloat, selected: Bool, prefs: UserDefaults) {
        if !panel.isVisible || selected != active { active = selected; style(prefs) }
        let frame = frameFor(host.rect,top:top)
        if panel.frame != frame { panel.setFrame(frame,display:true) }
        let width = 1/panel.backingScaleFactor
        if panel.contentView?.layer?.borderWidth != width { panel.contentView?.layer?.borderWidth = width }
        if !panel.isVisible || host.above != panel.windowNumber {
            panel.order(.above, relativeTo:host.id)
        }
    }
}

final class Controller: NSObject, NSApplicationDelegate {
    var overlays = [Int:Overlay]()
    var latest = Sample()
    var toolbar = ToolbarSettings.load()
    let status = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
    let reminder = Reminder()
    let startup = Integration()
    var timer: Timer?
    let reader = LogReader()
    let queue = DispatchQueue(label:"monitor.logs", qos:.utility)
    let prefs = UserDefaults.standard
    var key = "text"
    var nextRead = Date.distantPast
    var nextNotice = Date.distantPast
    var notice: ResetFeed?
    var xNotice: ResetFeed.Notice?
    var additional = [String:ResetFeed.Notice]()
    var nextChanges = Date.distantPast
    var nextAccount: Date?
    var accountIndex = 0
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
        status.button?.image = menuIcon(rgb(prefs.integer(forKey:"border"))) ?? NSImage(systemSymbolName:"speedometer",accessibilityDescription:"Codex Token Monitor")
        let menu = NSMenu()
        menu.addItem(withTitle:"顶栏内容…",action:#selector(editToolbar),keyEquivalent:"").target = self
        let sources = NSMenu()
        menu.addItem(withTitle:"重置预告来源",action:nil,keyEquivalent:"").submenu = sources
        for (name,url) in [("X · @thsottiaux",XMonitor.profile),("Codex Resets · 帖子索引","https://codex-resets.com/"),("GPT Resets","https://gpt-resets.com/"),("TiboSay","https://tibosay.com/"),("Resets.Page","https://resets.page/")] {
            let item = sources.addItem(withTitle:name,action:#selector(openSource(_:)),keyEquivalent:"")
            item.target = self
            item.representedObject = URL(string:url)
        }
        let extra = OfficialSources.accounts.map { ("X · @"+$0,"https://x.com/"+$0) } +
            [("OpenAI 服务状态","https://status.openai.com/"),("Codex 更新日志","https://learn.chatgpt.com/docs/changelog")]
        for (name,url) in extra {
            let item = sources.addItem(withTitle:name,action:#selector(openSource(_:)),keyEquivalent:"")
            item.target = self
            item.representedObject = URL(string:url)
        }
        reminder.install(in:menu)
        for (title,action) in [("文字颜色…",#selector(textColor)),("边框颜色…",#selector(borderColor)),
                               ("恢复默认颜色",#selector(reset))] {
            menu.addItem(withTitle:title,action:action,keyEquivalent:"").target = self
        }
        let attach = CommandLine.arguments.contains("--attach")
        let login = SMAppService.mainApp.status == .enabled
        startup.install(menu,prompt:!attach)
        menu.addItem(withTitle:"退出速率条",action:#selector(quit),keyEquivalent:"").target = self
        status.menu = menu
        if !attach && !login { launchCodex() }
        setPolling(active:false)
        tick()
    }
    func applicationDidBecomeActive(_ notification: Notification) { startup.updateStatus() }
    func applicationShouldHandleReopen(_ sender:NSApplication,hasVisibleWindows flag:Bool) -> Bool {
        launchCodex()
        return true
    }
    func launchCodex() {
        if let url = bundle {
            NSWorkspace.shared.openApplication(at:url,configuration:NSWorkspace.OpenConfiguration(),completionHandler:nil)
        }
    }
    func setPolling(active:Bool) {
        let interval: TimeInterval = active ? 1.0/60 : 1
        if timer?.timeInterval == interval { return }
        timer?.invalidate()
        timer = Timer.scheduledTimer(withTimeInterval:interval,repeats:true) { [weak self] _ in self?.tick() }
    }
    func apply() {
        status.button?.image = menuIcon(rgb(prefs.integer(forKey:"border")))
        for overlay in overlays.values { overlay.style(prefs) }
    }
    @objc func openSource(_ item:NSMenuItem) {
        if let url = item.representedObject as? URL { NSWorkspace.shared.open(url) }
    }
    @objc func editToolbar() {
        ToolbarEditor().edit(toolbar) { settings in
            self.toolbar = settings
            for overlay in self.overlays.values { overlay.display(self.latest,settings) }
        }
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
            let previous = target?.processIdentifier
            target = NSWorkspace.shared.runningApplications.first {
                $0.bundleIdentifier == "com.openai.codex" || $0.bundleURL?.lastPathComponent == "Codex.app"
            }
            setPolling(active:target != nil)
            if let app = target {
                previouslyAttached = true
                if previous != app.processIdentifier { reminder.beginSession(app.launchDate ?? now) }
            } else if !startup.enabled && (previouslyAttached || now.timeIntervalSince(launched)>45) {
                quit(); return
            }
        }
        let screenTop = NSScreen.screens.first?.frame.maxY ?? 0
        var visible = [Host]()
        if let app = target, !app.isHidden,
           let windows = CGWindowListCopyWindowInfo([.optionOnScreenOnly,.excludeDesktopElements], kCGNullWindowID) as? [Object] {
            visible = hosts(windows,pid:Int(app.processIdentifier))
        }
        let ids = Set(visible.map { $0.id })
        for id in Array(overlays.keys) where !ids.contains(id) {
            overlays[id]?.badge.hide()
            overlays.removeValue(forKey:id)?.panel.close()
        }
        for host in visible {
            let overlay = overlays[host.id] ?? Overlay()
            let resize = overlay.panel.frame.width != host.rect.width
            if overlays[host.id] == nil { overlays[host.id] = overlay }
            overlay.sync(host,top:screenTop,selected:target?.isActive == true && host.id == visible.first?.id,prefs:prefs)
            if resize { overlay.display(latest,toolbar) }
            overlay.badge.sync(overlay.panel,reminder:reminder,now:now,tint:overlay.label.textColor ?? .labelColor,countdown:toolbar.shown[3])
        }
        if visible.isEmpty { return }
        if toolbar.shown[6] {
            if now >= nextChanges {
                nextChanges = now.addingTimeInterval(21600)
                Task { @MainActor in self.additional["changes"] = await OfficialSources.fetch(OfficialSources.changes) }
            }
            if nextAccount == nil { nextAccount = now.addingTimeInterval(180) }
            if let due = nextAccount, now >= due {
                let name = OfficialSources.accounts[accountIndex]
                accountIndex = (accountIndex+1)%OfficialSources.accounts.count
                nextAccount = now.addingTimeInterval(300)
                Task { @MainActor in self.additional[name] = await XMonitor.fetch(account:name) }
            }
        }
        if toolbar.shown[6] && now >= nextNotice {
            Task { @MainActor in self.additional["status"] = await OfficialSources.fetch(OfficialSources.status) }
            nextNotice = now.addingTimeInterval(900)
            Task { @MainActor in self.xNotice = await XMonitor.fetch() }
            ResetFeed.fetch { feed in DispatchQueue.main.async { self.notice = feed } }
        }
        if !busy && now >= nextRead {
            busy = true
            nextRead = now.addingTimeInterval(1)
            queue.async {
                let value = self.reader.latest()
                DispatchQueue.main.async {
                    self.latest = value
                    var events = self.notice?.announcements ?? []
                    if let x = self.xNotice { events.append(x) }
                    events.append(contentsOf:self.additional.values)
                    self.latest.notice = ResetFeed(demoMode:false,dataSource:"combined",announcements:events)
                    for overlay in self.overlays.values { overlay.display(self.latest,self.toolbar) }
                    self.busy = false
                }
            }
        }
    }
}

if CommandLine.arguments.contains("--test") {
    RestClock.test()
    precondition(OfficialSources.relevant("Codex usage limits reset tomorrow by 4pm PT"))
    precondition(!OfficialSources.relevant("API error rates have recovered"))
    let posted = XMonitor.published(2136995950824673692)
    let announcement = XMonitor.parse("Codex reset tomorrow by 4pm PST",posted:posted,now:posted)
    precondition(announcement?.scheduledFor == "2026-12-28T00:00:00Z" && announcement?.scheduleType == "deadline")
    precondition(XMonitor.parse("No reset tomorrow at 4pm PT",posted:posted,now:posted) == nil)
    var toolbar = ToolbarSettings()
    toolbar.shown = [false,true,false,false,true,false,false]
    precondition(Sample().metrics(toolbar) == "TTFT 待测")
    toolbar.follow = false
    toolbar.quotePosition = 0
    let wide = toolbar.layout(width:1440,metrics:250,quote:400)
    precondition(wide.1.maxX < wide.0.minX && wide.0.midX == 720)
    precondition(toolbar.layout(width:640,metrics:250,quote:400).1.width == 0)
    precondition(menuIcon(.blue)?.size.width == 18)
    precondition(packed(rgb(0x0285FF)) == 0x0285FF)
    precondition(frameFor(CGRect(x:-10,y:120,width:900,height:640),top:1080).origin.y == 920)
    func window(_ id:Int, _ pid:Int, _ width:Int) -> Object {
        ["kCGWindowLayer":0,"kCGWindowNumber":id,"kCGWindowOwnerPID":pid,
         "kCGWindowBounds":["X":0,"Y":0,"Width":width,"Height":500]]
    }
    let pair = hosts([window(1,9,800),window(2,9,240),window(3,8,900),window(4,9,900)],pid:9)
    precondition(pair.map { $0.id } == [1,4] && pair.last?.above == 3)
    precondition(hosts([window(4,9,900)],pid:9).count == 1)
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
    feed(#"{"timestamp":"2026-01-01T00:00:22Z","type":"event_msg","payload":{"type":"token_count","rate_limits":{"limit_id":"codex","primary":{"used_percent":23,"window_minutes":300,"resets_at":1800000000}}}}"#)
    precondition(log.sample.label.contains("68.5") && log.sample.label.contains("77%"))
    precondition(log.sample.quotaText(at:Date(timeIntervalSince1970:1800000001)).contains("上次"))
    print("Geometry, colors and metrics passed")
    exit(0)
}
let application = NSApplication.shared
let controller = Controller()
application.setActivationPolicy(.accessory)
application.delegate = controller
application.run()
