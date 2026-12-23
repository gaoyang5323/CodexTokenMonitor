using System;
using System.IO;
using System.Windows.Controls;
using System.Windows.Media;
using Forms=System.Windows.Forms;
using Drawing=System.Drawing;

sealed class ColorSettings : IDisposable {
    public const string Blue="#0285FF", Purple="#B475FF";
    readonly string file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                     "CodexTokenMonitor","colors.txt");
    readonly Forms.NotifyIcon icon;
    readonly Forms.ContextMenuStrip menu=new Forms.ContextMenuStrip();
    public readonly RestClock Clock=RestClock.Load();
    public event Action Changed;
    public void Style(Border bar,Border frame) { Apply(bar,frame,text,outline); }
    string text=Purple,outline=Blue;
    public static bool Valid(string s) {
        return s!=null && System.Text.RegularExpressions.Regex.IsMatch(s,@"\A#[a-fA-F0-9]{6}\z");
    }
    public static void Apply(Border bar,Border frame,string text,string outline) {
        var brush=(Brush)new BrushConverter().ConvertFromString(text);
        foreach(string name in new[]{"Rate","Delay","Unit","Caption"})
            ((TextBlock)bar.FindName(name)).Foreground=brush;
        ((System.Windows.Shapes.Path)bar.FindName("Bolt")).Fill=brush;
        frame.BorderBrush=(Brush)new BrushConverter().ConvertFromString(outline);
    }
    public ColorSettings() {
        try {
            var lines=File.ReadAllLines(file);
            if(lines.Length==2 && Valid(lines[0]) && Valid(lines[1])) { text=lines[0]; outline=lines[1]; }
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
        Clock.AddMenu(menu);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("文字颜色…",null,delegate { Choose(true); });
        menu.Items.Add("边框颜色…",null,delegate { Choose(false); });
        menu.Items.Add("恢复默认颜色",null,delegate { text=Purple; outline=Blue; Save(); });
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("退出速率条",null,delegate { System.Windows.Application.Current.Shutdown(); });
        icon=new Forms.NotifyIcon { Text="Codex Token Monitor", Icon=Drawing.SystemIcons.Information,
            ContextMenuStrip=menu, Visible=true };
    }
    void Choose(bool foreground) {
        using(var picker=new Forms.ColorDialog { FullOpen=true,AnyColor=true,
            Color=Drawing.ColorTranslator.FromHtml(foreground ? text : outline) }) {
            if(picker.ShowDialog()!=Forms.DialogResult.OK) return;
            var rgb="#"+(picker.Color.ToArgb()&0xffffff).ToString("X6");
            if(foreground) text=rgb; else outline=rgb;
            Save();
        }
    }
    void Save() {
        if(Changed!=null) Changed();
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllLines(file,new[]{text,outline});
        } catch(Exception) { Forms.MessageBox.Show("已应用颜色，但无法保存到当前用户目录。"); }
    }
    public void Dispose() { icon.Visible=false; icon.Dispose(); menu.Dispose(); }
}
