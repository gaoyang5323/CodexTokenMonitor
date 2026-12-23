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
    int theme=0;
    string custom="#7667FF",glassText,glassEdge;
    string ThemeFile { get { return Path.Combine(Path.GetDirectoryName(file),"glass-theme.txt"); } }
    Glass Current { get { return theme<0?null:theme==Glass.Themes.Length?Glass.Custom(custom):Glass.Themes[theme]; } }
    public void Style(Border bar,Border frame,RestBadge badge) {
        var g=Current;
        Apply(bar,frame,g==null?text:(glassText??g.Ink),outline);
        if(g!=null) g.Paint(bar,frame,glassEdge);
        else {
            Glass.Surface(frame).Tag=null; Glass.Surface(frame).Background=null; bar.Background=Brushes.Transparent; bar.Effect=null;
            bar.BorderThickness=new System.Windows.Thickness(0); bar.BorderBrush=null;
        }
        if(badge!=null) badge.Theme(g);
    }
    void SelectTheme(int index) {
        theme=index; glassText=glassEdge=null; Save();
    }
    void AddThemes() {
        var list=new Forms.ToolStripMenuItem("外观主题");
        menu.Items.Add(list);
        for(int i=-1;i<Glass.Themes.Length;i++) {
            int value=i;
            var option=list.DropDownItems.Add(i<0?"极简透明":Glass.Themes[i].Name,null,delegate { SelectTheme(value); });
            option.Tag=i;
        }
        var customOption=list.DropDownItems.Add("自定义玻璃主色…",null,delegate {
            using(var pick=new Forms.ColorDialog { FullOpen=true, AnyColor=true, Color=Drawing.ColorTranslator.FromHtml(custom) }) {
                if(pick.ShowDialog()!=Forms.DialogResult.OK) return;
                custom="#"+(pick.Color.ToArgb()&0xffffff).ToString("X6");
                SelectTheme(Glass.Themes.Length);
            }
        });
        customOption.Tag=Glass.Themes.Length;
        menu.Opening+=delegate {
            list.Text="外观主题 · "+(theme<0?"极简透明":Current.Name);
            foreach(Forms.ToolStripMenuItem option in list.DropDownItems) option.Checked=(int)option.Tag==theme;
        };
    }
    string text=Purple,outline=Blue;
    public static bool Valid(string s) {
        return s!=null && System.Text.RegularExpressions.Regex.IsMatch(s,@"\A#[a-fA-F0-9]{6}\z");
    }
    public static void Apply(Border bar,Border frame,string text,string outline) {
        var brush=(Brush)new BrushConverter().ConvertFromString(text);
        foreach(string name in new[]{"Rate","Delay","Unit","Caption","Quota"})
            ((TextBlock)bar.FindName(name)).Foreground=brush;
        ((System.Windows.Shapes.Path)bar.FindName("Bolt")).Fill=brush;
        ((System.Windows.Shapes.Ellipse)bar.FindName("QuotaTrack")).Stroke=brush;
        ((System.Windows.Shapes.Path)bar.FindName("QuotaArc")).Stroke=brush;
        frame.BorderBrush=(Brush)new BrushConverter().ConvertFromString(outline);
    }
    public ColorSettings() {
        try {
            var lines=File.ReadAllLines(file);
            if(lines.Length==2 && Valid(lines[0]) && Valid(lines[1])) { text=lines[0]; outline=lines[1]; }
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
        try {
            var lines=File.ReadAllLines(ThemeFile);
            int n;
            if(lines.Length==4 && int.TryParse(lines[0],out n) && n>=-1 && n<=Glass.Themes.Length && Valid(lines[1])) {
                theme=n; custom=lines[1];
                glassText=Valid(lines[2])?lines[2]:null;
                glassEdge=Valid(lines[3])?lines[3]:null;
            }
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
        AddThemes();
        Clock.AddMenu(menu);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("文字颜色…",null,delegate { Choose(true); });
        menu.Items.Add("边框颜色…",null,delegate { Choose(false); });
        menu.Items.Add("恢复默认颜色",null,delegate { if(theme<0) { text=Purple; outline=Blue; } else glassText=glassEdge=null; Save(); });
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("退出速率条",null,delegate { System.Windows.Application.Current.Shutdown(); });
        menu.RenderMode=Forms.ToolStripRenderMode.System;
        menu.Font=new Drawing.Font("Microsoft YaHei UI",10f);
        foreach(Forms.ToolStripMenuItem item in System.Linq.Enumerable.OfType<Forms.ToolStripMenuItem>(menu.Items)) {
            item.Padding=new Forms.Padding(2,4,2,4);
            if(item.HasDropDownItems) {
                item.DropDown.RenderMode=Forms.ToolStripRenderMode.System;
                item.DropDown.Font=menu.Font;
                foreach(Forms.ToolStripItem child in item.DropDownItems) child.Padding=new Forms.Padding(2,4,2,4);
            }
        }
        icon=new Forms.NotifyIcon { Text="Codex Token Monitor", Icon=Drawing.SystemIcons.Information,
            ContextMenuStrip=menu, Visible=true };
    }
    void Choose(bool foreground) {
        using(var picker=new Forms.ColorDialog { FullOpen=true,AnyColor=true,
            Color=Drawing.ColorTranslator.FromHtml(theme<0?(foreground?text:outline):foreground?(glassText??Current.Ink):(glassEdge??Blue)) }) {
            if(picker.ShowDialog()!=Forms.DialogResult.OK) return;
            var rgb="#"+(picker.Color.ToArgb()&0xffffff).ToString("X6");
            if(theme<0) { if(foreground) text=rgb; else outline=rgb; }
            else if(foreground) glassText=rgb; else glassEdge=rgb;
            Save();
        }
    }
    void Save() {
        if(Changed!=null) Changed();
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            if(theme<0) File.WriteAllLines(file,new[]{text,outline});
            File.WriteAllLines(ThemeFile,new[]{theme.ToString(),custom,glassText??"-",glassEdge??"-"});
        } catch(Exception) { Forms.MessageBox.Show("已应用颜色，但无法保存到当前用户目录。"); }
    }
    public void Dispose() { icon.Visible=false; icon.Dispose(); menu.Dispose(); }
}
