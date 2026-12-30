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
    Drawing.Icon pulse;
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr handle);
    internal static Drawing.Icon MakeIcon(Glass g) {
        using(var canvas=new Drawing.Bitmap(128,128))
        using(var ctx=Drawing.Graphics.FromImage(canvas))
        using(var tile=new Drawing.Drawing2D.GraphicsPath())
        using(var fill=new Drawing.Drawing2D.LinearGradientBrush(new Drawing.Point(0,0),new Drawing.Point(128,128),
            Drawing.Color.FromArgb(g.Left.R,g.Left.G,g.Left.B),Drawing.Color.FromArgb(g.Right.R,g.Right.G,g.Right.B)))
        using(var tint=new Drawing.SolidBrush(Drawing.Color.FromArgb(145,g.Mid.R,g.Mid.G,g.Mid.B)))
        using(var pen=new Drawing.Pen(Drawing.Color.White,14)) {
            ctx.SmoothingMode=Drawing.Drawing2D.SmoothingMode.AntiAlias;
            tile.AddArc(2,2,64,64,180,90); tile.AddArc(62,2,64,64,270,90);
            tile.AddArc(62,62,64,64,0,90); tile.AddArc(2,62,64,64,90,90); tile.CloseFigure();
            ctx.FillPath(fill,tile); ctx.FillPath(tint,tile);
            using(var shade=new Drawing.SolidBrush(Drawing.Color.FromArgb(55,0,0,36))) ctx.FillPath(shade,tile);
            pen.StartCap=pen.EndCap=Drawing.Drawing2D.LineCap.Round;
            pen.LineJoin=Drawing.Drawing2D.LineJoin.Round;
            ctx.DrawLines(pen,new[]{new Drawing.Point(19,69),new Drawing.Point(39,69),new Drawing.Point(55,30),
                new Drawing.Point(74,98),new Drawing.Point(88,59),new Drawing.Point(109,59)});
            using(var small=new Drawing.Bitmap(canvas,Forms.SystemInformation.SmallIconSize)) {
                var handle=small.GetHicon();
                try { return (Drawing.Icon)Drawing.Icon.FromHandle(handle).Clone(); }
                finally { DestroyIcon(handle); }
            }
        }
    }
    readonly Forms.ContextMenuStrip menu=new Forms.ContextMenuStrip();
    public readonly Toolbar Content;
    public readonly RestClock Clock=RestClock.Load();
    public event Action Changed, LayoutChanged;
    int theme=0;
    string custom="#7667FF",glassText,glassEdge;
    string ThemeFile { get { return Path.Combine(Path.GetDirectoryName(file),"glass-theme.txt"); } }
    Glass Current { get { return theme<0?null:theme==Glass.Themes.Length?Glass.Custom(custom):Glass.Themes[theme]; } }
    public void Style(Border bar,Border frame,RestBadge badge) {
        var g=Current;
        Apply(bar,frame,g==null?text:(glassText??g.Ink),outline);
        if(g!=null) g.Paint(bar,frame,glassEdge);
        else {
            Glass.Surface(frame).Background=null; bar.Background=Brushes.Transparent; bar.Effect=null;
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
        foreach(string name in new[]{"Rate","Delay","Unit","Caption","Quota","Motto","Personal","Official"})
            ((TextBlock)bar.FindName(name)).Foreground=brush;
        foreach(string iconName in new[]{"PersonalIcon","OfficialIcon"})
            ((System.Windows.Shapes.Path)bar.FindName(iconName)).Stroke=brush;
        ((System.Windows.Shapes.Path)bar.FindName("Bolt")).Fill=brush;
        ((System.Windows.Shapes.Ellipse)bar.FindName("QuotaTrack")).Stroke=brush;
        ((System.Windows.Shapes.Path)bar.FindName("QuotaArc")).Stroke=brush;
        frame.BorderBrush=(Brush)new BrushConverter().ConvertFromString(outline);
    }
    public ColorSettings(Integration startup,bool prompt) {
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
        Content=Toolbar.Load(Path.Combine(Path.GetDirectoryName(file),"toolbar.txt"));
        menu.Items.Add("顶栏内容…",null,delegate {
            Content.Edit(delegate { if(LayoutChanged!=null) LayoutChanged(); });
        });
        var sources=new Forms.ToolStripMenuItem("重置预告来源");
        sources.DropDownItems.Add("X · @thsottiaux",null,delegate { System.Diagnostics.Process.Start("https://x.com/thsottiaux"); });
        sources.DropDownItems.Add("Codex Resets · 帖子索引",null,delegate { System.Diagnostics.Process.Start("https://codex-resets.com/"); });
        sources.DropDownItems.Add("Resets.Page",null,delegate { System.Diagnostics.Process.Start("https://resets.page/"); });
        sources.DropDownItems.Add("GPT Resets",null,delegate { System.Diagnostics.Process.Start("https://gpt-resets.com/"); });
        sources.DropDownItems.Add("TiboSay",null,delegate { System.Diagnostics.Process.Start("https://tibosay.com/"); });
        foreach(string account in OfficialSources.Accounts) {
            string profile="https://x.com/"+account;
            sources.DropDownItems.Add("X · @"+account,null,delegate { System.Diagnostics.Process.Start(profile); });
        }
        sources.DropDownItems.Add("OpenAI 服务状态",null,delegate { System.Diagnostics.Process.Start("https://status.openai.com/"); });
        sources.DropDownItems.Add("Codex 更新日志",null,delegate { System.Diagnostics.Process.Start("https://learn.chatgpt.com/docs/changelog"); });
        menu.Items.Add(sources);
        AddThemes();
        Clock.AddMenu(menu);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("文字颜色…",null,delegate { Choose(true); });
        var trayColor=menu.Items.Add("托盘图标颜色…",null,delegate { Choose(false); });
        menu.Opening+=delegate { trayColor.Visible=theme<0; };
        menu.Items.Add("恢复默认颜色",null,delegate { if(theme<0) { text=Purple; outline=Blue; } else glassText=glassEdge=null; Save(); });
        menu.Items.Add(new Forms.ToolStripSeparator());
        startup.Install(menu,prompt);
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
        pulse=MakeIcon(Current??Glass.Custom(outline));
        icon=new Forms.NotifyIcon { Text="Codex Token Monitor", Icon=pulse,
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
        var old=pulse;
        icon.Icon=pulse=MakeIcon(Current??Glass.Custom(outline));
        old.Dispose();
        if(Changed!=null) Changed();
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            if(theme<0) File.WriteAllLines(file,new[]{text,outline});
            File.WriteAllLines(ThemeFile,new[]{theme.ToString(),custom,glassText??"-",glassEdge??"-"});
        } catch(Exception) { Forms.MessageBox.Show("已应用颜色，但无法保存到当前用户目录。"); }
    }
    public void Dispose() { icon.Visible=false; icon.Dispose(); pulse.Dispose(); menu.Dispose(); }
}
