import Cocoa
import ServiceManagement

final class Integration: NSObject, NSMenuDelegate {
    private let service = SMAppService.mainApp
    private let item = NSMenuItem(title:"随 Codex 自动启动",action:nil,keyEquivalent:"")
    private let asked = "startupAsked"
    private(set) var enabled = false

    private func refresh() {
        enabled = service.status == .enabled
        item.state = enabled ? .on : .off
        item.title = service.status == .requiresApproval ? "随 Codex 自动启动（待批准）" : "随 Codex 自动启动"
    }
    private func confirm(_ title:String, _ detail:String, _ action:String) -> Bool {
        let alert = NSAlert()
        alert.messageText = title
        alert.informativeText = detail
        alert.addButton(withTitle:action)
        alert.addButton(withTitle:"取消")
        NSApp.activate(ignoringOtherApps:true)
        return alert.runModal() == .alertFirstButtonReturn
    }
    func install(_ menu:NSMenu, prompt:Bool) {
        menu.delegate = self
        item.target = self
        item.action = #selector(toggle)
        menu.addItem(item)
        menu.addItem(withTitle:"卸载速率条…",action:#selector(uninstall),keyEquivalent:"").target = self
        refresh()
        if prompt && service.status == .notRegistered && !UserDefaults.standard.bool(forKey:asked) {
            UserDefaults.standard.set(true,forKey:asked)
            if confirm("随 Codex 自动启动？","登录后驻留菜单栏，打开 Codex 时自动显示速率条。可在此菜单关闭或卸载。请先将本应用移至「应用程序」。","开启") { toggle() }
        }
    }
    @objc private func toggle() {
        do {
            if service.status == .enabled || service.status == .requiresApproval {
                try service.unregister()
            } else {
                try service.register()
                if service.status == .requiresApproval { SMAppService.openSystemSettingsLoginItems() }
            }
        } catch { NSAlert(error:error).runModal() }
        refresh()
    }
    @objc private func uninstall() {
        guard confirm("卸载速率条？","移除登录项并将本应用移至废纸篓。保留个人设置。","卸载") else { return }
        do {
            if service.status == .enabled || service.status == .requiresApproval { try service.unregister() }
            refresh()
            let url = Bundle.main.bundleURL
            guard url.pathExtension == "app", Bundle.main.bundleIdentifier == "io.github.gaoyang5323.CodexTokenMonitor" else { return }
            try FileManager.default.trashItem(at:url,resultingItemURL:nil)
            UserDefaults.standard.removeObject(forKey:asked)
            NSApp.terminate(nil)
        } catch { NSAlert(error:error).runModal() }
    }
    func menuNeedsUpdate(_ menu:NSMenu) { refresh() }
    func updateStatus() { refresh() }
}
