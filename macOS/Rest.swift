import Cocoa

struct RestClock {
    var minutes = 60
    var preview = false
    private(set) var deadline: Date?

    mutating func start(_ launch: Date) {
        if deadline == nil { restart(launch) }
    }
    mutating func restart(_ now: Date) {
        preview = false
        deadline = now.addingTimeInterval(Double(minutes * 60))
    }
    func remaining(_ now: Date) -> Int? {
        if preview { return 0 }
        guard minutes > 0, let end = deadline else { return nil }
        return max(0, Int(ceil(end.timeIntervalSince(now))))
    }
    static func test() {
        let now = Date(timeIntervalSince1970: 1000)
        var clock = RestClock()
        clock.start(now)
        clock.start(now.addingTimeInterval(120))
        precondition(clock.remaining(now.addingTimeInterval(3599)) == 1)
        precondition(clock.remaining(now.addingTimeInterval(3600)) == 0)
        clock.minutes = 0
        precondition(clock.remaining(now) == nil)
        clock.preview = true
        precondition(clock.remaining(now) == 0)
        clock.minutes = 7
        clock.restart(now)
        precondition(clock.remaining(now) == 420)
    }
}

final class Reminder: NSObject {
    private var clock = RestClock()
    private let key = "restMinutes"
    private let root = NSMenuItem(title: "休息提醒", action: nil, keyEquivalent: "")
    func install(in menu: NSMenu) {
        let stored = UserDefaults.standard.object(forKey:key) as? Int ?? 60
        if (0...720).contains(stored) { clock.minutes = stored }
        let options = NSMenu()
        for value in [25,45,60,90,120,0] {
            let item = options.addItem(withTitle:value == 0 ? "关闭提醒" : "\(value) 分钟",
                                       action:#selector(selectInterval(_:)),keyEquivalent:"")
            item.tag = value
            item.target = self
        }
        options.addItem(withTitle:"自定义分钟数…",action:#selector(custom),keyEquivalent:"").target = self
        options.addItem(.separator())
        options.addItem(withTitle:"立即试提醒",action:#selector(preview),keyEquivalent:"").target = self
        options.addItem(withTitle:"重新计时",action:#selector(restart),keyEquivalent:"").target = self
        root.submenu = options
        menu.addItem(root)
        menu.addItem(.separator())
        updateTitle()
    }
    private func updateTitle() {
        root.title = clock.minutes == 0 ? "休息提醒 · 已关闭" : "休息提醒 · \(clock.minutes) 分钟"
    }
    func beginSession(_ launch:Date) { clock.restart(launch) }
    func remaining(_ now:Date) -> Int? { clock.remaining(now) }
    private func change(_ value:Int) {
        clock.minutes = value
        UserDefaults.standard.set(value,forKey:key)
        restart()
        updateTitle()
    }
    @objc private func selectInterval(_ sender:NSMenuItem) { change(sender.tag) }
    @objc private func preview() { clock.preview = true }
    @objc func restart() { clock.restart(Date()) }
    @objc private func custom() {
        let dialog = NSAlert()
        dialog.messageText = "休息间隔（1–720 分钟）"
        let field = NSTextField(frame:NSRect(x:0,y:0,width:200,height:24))
        field.integerValue = clock.minutes == 0 ? 60 : clock.minutes
        dialog.accessoryView = field
        dialog.addButton(withTitle:"开始计时")
        dialog.addButton(withTitle:"取消")
        NSApp.activate(ignoringOtherApps:true)
        dialog.window.initialFirstResponder = field
        while dialog.runModal() == .alertFirstButtonReturn {
            if let n = Int(field.stringValue), (1...720).contains(n) { change(n); return }
            dialog.informativeText = "请输入 1 到 720 之间的整数。"
        }
    }
}

// Only the small reminder panel accepts clicks, and only after the deadline.
final class RestBadge {
    let panel = NSPanel(contentRect:NSRect(x:0,y:0,width:96,height:28),
                        styleMask:[.borderless,.nonactivatingPanel],backing:.buffered,defer:false)
    private let button = NSButton(title:"",target:nil,action:nil)
    private var last: Int?
    init() {
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = false
        panel.hidesOnDeactivate = false
        panel.isReleasedWhenClosed = false
        panel.ignoresMouseEvents = true
        button.isBordered = false
        button.wantsLayer = true
        button.layer?.cornerRadius = 14
        button.action = #selector(Reminder.restart)
        panel.contentView = button
    }
    func sync(_ parent:NSPanel, reminder:Reminder, now:Date, tint:NSColor, countdown:Bool) {
        guard let left = reminder.remaining(now), countdown || left == 0 else {
            if panel.isVisible { hide() }
            return
        }
        let frame = parent.frame
        let origin = NSPoint(x:frame.maxX-270, y:frame.minY+6)
        if panel.frame.origin != origin { panel.setFrameOrigin(origin) }
        if last != left || button.contentTintColor != tint {
            last = left
            button.contentTintColor = tint
            button.target = reminder
            panel.ignoresMouseEvents = left != 0
            button.layer?.borderColor = NSColor.white.cgColor
            button.layer?.borderWidth = left == 0 ? 2 : left <= 120 ? 1 : 0
            button.layer?.backgroundColor = (left <= 120 ? rgb(0xFFD464) : NSColor.clear).cgColor
            let title = left == 0 ? "☕ 休息一下" : String(format:"☕ %02d:%02d",left/60,left%60)
            button.attributedTitle = NSAttributedString(string:title,attributes:[
                .foregroundColor:left <= 120 ? NSColor.black : tint,
                .font:NSFont.monospacedDigitSystemFont(ofSize:left == 0 ? 14 : 13,weight:left <= 120 ? .bold : .semibold)])
            button.toolTip = left == 0 ? "点击重新计时" : nil
        }
        if left == 0 {
            let pulse = NSWorkspace.shared.accessibilityDisplayShouldReduceMotion ? 0 : (1+cos(now.timeIntervalSinceReferenceDate * .pi))/2
            button.layer?.backgroundColor = NSColor(srgbRed:1, green:CGFloat(120+55*pulse)/255, blue:CGFloat(45+25*pulse)/255, alpha:1).cgColor
        }
        if panel.parent == nil { parent.addChildWindow(panel,ordered:.above) }
        if !panel.isVisible { panel.orderFrontRegardless() }
    }
    func hide() {
        panel.parent?.removeChildWindow(panel)
        panel.orderOut(nil)
        last = nil
    }
}
