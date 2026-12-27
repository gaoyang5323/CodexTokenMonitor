import AppKit

struct ToolbarSettings: Codable {
    var shown = [true,true,true,true,true,true,false]
    var motto = ""
    var position = 50.0
    var quotePosition = 75.0
    var follow = true

    static func load() -> Self {
        guard let data = UserDefaults.standard.data(forKey:"toolbar"),
              var saved = try? JSONDecoder().decode(Self.self,from:data),
              [5,7].contains(saved.shown.count) else { return Self() }
        if saved.shown.count == 5 { saved.shown += [true,false] }
        return saved
    }

    func layout(width:CGFloat, metrics:CGFloat, quote:CGFloat) -> (CGRect,CGRect) {
        let left:CGFloat = 120
        let right = width-282
        let meter = min(metrics,right-left)
        let gap:CGFloat = meter > 0 ? 18 : 0
        let room = right-left-meter-gap
        let size = room >= 48 ? min(300,room,quote) : 0
        func place(_ target:Double,_ length:CGFloat,_ low:CGFloat,_ high:CGFloat) -> CGFloat {
            let middle = max(low,min(high-length,(width-length)/2))
            if target <= 50 { return low+(middle-low)*CGFloat(target)/50 }
            return middle+(high-length-middle)*CGFloat(target-50)/50
        }
        var x = place(position,meter+(size > 0 ? size+gap : 0),left,right)
        var q = x+meter+gap
        if !follow && size > 0 {
            let before = meter > 0 && quotePosition < position
            x = place(position,meter,left+(before ? size+gap : 0),right-(before ? 0 : size+gap))
            q = before ? place(quotePosition,size,left,x-gap)
                       : place(quotePosition,size,meter > 0 ? x+meter+gap : left,right)
        }
        return (CGRect(x:x,y:11,width:meter,height:18),CGRect(x:q,y:11,width:size,height:18))
    }
}

final class ToolbarEditor: NSObject, NSTextFieldDelegate {
    let dialog = NSAlert()
    let view = NSView(frame:NSRect(x:0,y:0,width:360,height:308))
    let input = NSTextField(frame:NSRect(x:0,y:164,width:360,height:24))
    let follow = NSButton(checkboxWithTitle:"格言跟随指标",target:nil,action:nil)
    let sliders = [NSSlider(),NSSlider()]
    var checks = [NSButton]()
    var presets = [NSButton]()
    var preview: ((ToolbarSettings)->Void)?

    func edit(_ old:ToolbarSettings, preview:@escaping (ToolbarSettings)->Void) {
        self.preview = preview
        dialog.messageText = "顶栏内容"
        dialog.informativeText = "格言留空时隐藏。隐藏倒计时后，到点仍会提醒。"
        for (i,name) in ["输出速率","首字等待 (TTFT)","剩余额度","休息倒计时","个人格言","个人恢复时间","官方预告（联网）"].enumerated() {
            let box = NSButton(checkboxWithTitle:name,target:self,action:#selector(update))
            box.frame = NSRect(x:CGFloat(i%2)*180,y:278-CGFloat(i/2)*28,width:175,height:24)
            box.state = old.shown[i] ? .on : .off
            checks.append(box)
            view.addSubview(box)
        }
        input.stringValue = old.motto
        input.placeholderString = "输入个人格言"
        input.usesSingleLineMode = true
        input.delegate = self
        view.addSubview(input)
        let title = NSTextField(labelWithString:"指标位置")
        title.frame = NSRect(x:0,y:130,width:160,height:22)
        view.addSubview(title)
        follow.frame = NSRect(x:0,y:56,width:180,height:24)
        follow.state = old.follow ? .on : .off
        follow.target = self
        follow.action = #selector(update)
        view.addSubview(follow)
        for (i,slider) in sliders.enumerated() {
            let y:CGFloat = i == 0 ? 96 : 20
            slider.frame = NSRect(x:0,y:y,width:190,height:24)
            slider.maxValue = 100
            slider.doubleValue = i == 0 ? old.position : old.quotePosition
            slider.isContinuous = true
            slider.target = self
            slider.action = #selector(update)
            view.addSubview(slider)
            for (j,name) in ["左","中","右"].enumerated() {
                let button = NSButton(title:name,target:self,action:#selector(snap(_:)))
                button.tag = i*3+j
                button.frame = NSRect(x:196+CGFloat(j)*55,y:y-3,width:54,height:30)
                view.addSubview(button)
                presets.append(button)
            }
        }
        update()
        dialog.accessoryView = view
        dialog.addButton(withTitle:"保存")
        dialog.addButton(withTitle:"取消")
        NSApp.activate(ignoringOtherApps:true)
        dialog.window.initialFirstResponder = input
        if dialog.runModal() == .alertFirstButtonReturn {
            UserDefaults.standard.set(try? JSONEncoder().encode(value),forKey:"toolbar")
        } else { preview(old) }
    }
    var value: ToolbarSettings {
        ToolbarSettings(shown:checks.map { $0.state == .on },
                        motto:input.stringValue.components(separatedBy:.newlines).joined(separator:" ").trimmingCharacters(in:.whitespaces),
                        position:sliders[0].doubleValue,quotePosition:sliders[1].doubleValue,follow:follow.state == .on)
    }
    func controlTextDidChange(_ obj:Notification) {
        if !input.stringValue.isEmpty { checks[4].state = .on }
        update()
    }
    @objc func snap(_ sender:NSButton) {
        sliders[sender.tag/3].doubleValue = Double(sender.tag%3)*50
        update()
    }
    @objc func update() {
        sliders[1].isEnabled = follow.state == .off
        for button in presets.dropFirst(3) { button.isEnabled = sliders[1].isEnabled }
        preview?(value)
    }
}
