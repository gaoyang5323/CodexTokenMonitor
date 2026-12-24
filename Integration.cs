using System;
using System.Diagnostics;
using System.IO;
using Forms=System.Windows.Forms;

sealed class Integration {
    readonly string folder, target, link, asked;
    readonly dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
    public bool Enabled { get; private set; }
    public Integration(string root,string startup) {
        folder=root;
        target=Path.Combine(root,"CodexTokenMonitor.exe");
        link=Path.Combine(startup,"CodexTokenMonitor.lnk");
        asked=Path.Combine(root,"startup-asked.txt");
        Enabled=Owned(link);
    }
    bool Owned(string path) {
        return File.Exists(path) && String.Equals((string)shell.CreateShortcut(path).TargetPath,target,StringComparison.OrdinalIgnoreCase);
    }
    void Set(bool enable) {
        if(File.Exists(link) && !Owned(link)) throw new IOException("启动目录中存在同名快捷方式，已保留原文件。");
        if(enable) {
            Directory.CreateDirectory(folder);
            if(!String.Equals(Forms.Application.ExecutablePath,target,StringComparison.OrdinalIgnoreCase))
                File.Copy(Forms.Application.ExecutablePath,target,true);
            dynamic shortcut=shell.CreateShortcut(link);
            shortcut.TargetPath=target;
            shortcut.WorkingDirectory=folder;
            shortcut.Arguments="--watch";
            shortcut.Save();
            if(!Owned(link)) throw new IOException("无法创建登录启动快捷方式。");
        } else if(Owned(link)) File.Delete(link);
        Enabled=enable;
    }
    public void Install(Forms.ContextMenuStrip menu,bool prompt) {
        if(prompt && !Enabled && !File.Exists(asked)) {
            try {
                bool yes=Forms.MessageBox.Show("开启后将程序复制到当前用户的本地应用目录，并在登录后驻留托盘。打开 Codex 时自动显示速率条，关闭后仅保留监听。可随时在托盘关闭或卸载。","随 Codex 自动启动？",Forms.MessageBoxButtons.YesNo,Forms.MessageBoxIcon.Question)==Forms.DialogResult.Yes;
                if(yes) Set(true);
                Directory.CreateDirectory(folder);
                File.WriteAllText(asked,"1");
            } catch(Exception e) { Forms.MessageBox.Show(e.Message); }
        }
        var item=new Forms.ToolStripMenuItem("随 Codex 自动启动") { Checked=Enabled };
        item.Click+=delegate {
            try { Set(!Enabled); item.Checked=Enabled; }
            catch(Exception e) { Forms.MessageBox.Show(e.Message); }
        };
        menu.Items.Add(item);
        menu.Items.Add("卸载速率条…",null,delegate {
            if(Forms.MessageBox.Show("移除登录启动、已安装的速率条及其快捷方式？保留个人设置和下载的原文件。","卸载速率条",Forms.MessageBoxButtons.OKCancel)!=Forms.DialogResult.OK) return;
            try {
                Uninstall();
                System.Windows.Application.Current.Shutdown();
            } catch(Exception e) { Forms.MessageBox.Show(e.Message); }
        });
    }
    void Uninstall() {
        Set(false);
        foreach(var location in new[]{Environment.SpecialFolder.DesktopDirectory,Environment.SpecialFolder.Programs}) {
            string root=Environment.GetFolderPath(location);
            string shortcut=Path.Combine(root,"Codex + Token Monitor.lnk");
            if(Owned(shortcut)) File.Delete(shortcut);
            string legacy=Path.Combine(root,"Codex.lnk");
            if(Owned(legacy)) File.Copy(Path.Combine(folder,"Codex.original.lnk"),legacy,true);
        }
        File.Delete(asked);
        if(!File.Exists(target)) return;
        if(!String.Equals(Forms.Application.ExecutablePath,target,StringComparison.OrdinalIgnoreCase)) {
            File.Delete(target);
            return;
        }
        // The running image stays locked until this process exits.
        var script="Wait-Process -Id "+Process.GetCurrentProcess().Id+" -ErrorAction SilentlyContinue; "+
            @"Remove-Item -LiteralPath (Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'CodexTokenMonitor\CodexTokenMonitor.exe')";
        Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe"),
            "-NoProfile -NonInteractive -Command \""+script+"\"") { UseShellExecute=false, CreateNoWindow=true });
    }
    public static void Test() {
        var temp=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString())).FullName;
        var test=new Integration(temp,temp);
        try {
            test.Set(true);
            if(!new Integration(temp,temp).Enabled || (string)test.shell.CreateShortcut(test.link).Arguments!="--watch")
                throw new Exception("Startup shortcut");
            test.Set(false);
            if(File.Exists(test.link)) throw new Exception("Disable startup");
            File.WriteAllText(test.link,"foreign");
            try { test.Set(true); throw new Exception("Overwrote shortcut"); } catch(IOException) {} catch(System.Runtime.InteropServices.COMException) {}
            if(File.ReadAllText(test.link)!="foreign") throw new Exception("Shortcut changed");
        } finally { File.Delete(test.link); File.Delete(test.target); Directory.Delete(temp); }
    }
}
