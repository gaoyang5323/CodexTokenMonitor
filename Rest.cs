using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Interop;
using Forms=System.Windows.Forms;

sealed class RestClock {
    public int Minutes { get; private set; }
    public DateTime Deadline { get; private set; }
    public bool Preview { get; private set; }
    public RestClock(int minutes) { Minutes=minutes; }
    public void Start(DateTime now) {
        if(Deadline==default(DateTime)) Reset(now);
    }
    public void Reset(DateTime now) {
        Preview=false;
        Deadline=now.AddMinutes(Minutes);
    }
    public void TryNow() { Preview=true; }
    public int Left(DateTime now) {
        if(Minutes==0 && !Preview) return -1;
        return Preview ? 0 : (int)Math.Max(0, Math.Ceiling((Deadline-now).TotalSeconds));
    }
    public void Change(int minutes,DateTime now) {
        Minutes=minutes; Reset(now);
    }
    static readonly string file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                             "CodexTokenMonitor","rest-minutes.txt");
    public static RestClock Load() {
        int n;
        try {
            if(int.TryParse(File.ReadAllText(file),out n) && n>=0 && n<=720) return new RestClock(n);
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
        return new RestClock(60);
    }
    void Save(int minutes) {
        Change(minutes,DateTime.UtcNow);
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file,minutes.ToString());
        } catch(Exception) { Forms.MessageBox.Show("已应用休息时间，但无法保存设置。"); }
    }
    public void AddMenu(Forms.ContextMenuStrip menu) {
        var item=new Forms.ToolStripMenuItem("休息提醒");
        menu.Items.Add(item);
        foreach(int n in new[]{25,45,60,90,120,0}) {
            int value=n;
            var option=item.DropDownItems.Add(n==0?"关闭提醒":n+" 分钟",null,delegate { Save(value); });
            option.Tag=value;
        }
        item.DropDownItems.Add("自定义分钟数…",null,delegate {
            using(var form=new Forms.Form { Text="休息间隔（1–720 分钟）",Width=292,Height=105,
                StartPosition=Forms.FormStartPosition.CenterScreen,FormBorderStyle=Forms.FormBorderStyle.FixedDialog,
                MinimizeBox=false,MaximizeBox=false,TopMost=true }) {
                var input=new Forms.NumericUpDown { Left=16,Top=18,Width=130,Minimum=1,Maximum=720,
                    Value=Minutes>0?Minutes:60 };
                var ok=new Forms.Button { Text="开始计时",Left=156,Top=16,Width=100,DialogResult=Forms.DialogResult.OK };
                form.Controls.Add(input); form.Controls.Add(ok); form.AcceptButton=ok;
                if(form.ShowDialog()==Forms.DialogResult.OK) Save((int)input.Value);
            }
        });
        item.DropDownItems.Add(new Forms.ToolStripSeparator());
        item.DropDownItems.Add("立即试提醒",null,delegate { TryNow(); });
        item.DropDownItems.Add("重新计时",null,delegate { Reset(DateTime.UtcNow); });
        menu.Opening+=delegate {
            item.Text="休息提醒 · "+(Minutes==0?"已关闭":Minutes+" 分钟");
            foreach(Forms.ToolStripItem child in item.DropDownItems)
                if(child.Tag is int) ((Forms.ToolStripMenuItem)child).Checked=(int)child.Tag==Minutes;
        };
    }
    public static void Test() {
        var t=DateTime.UtcNow;
        var c=new RestClock(60);
        c.Start(t); c.Start(t.AddMinutes(20));
        if(c.Left(t.AddSeconds(3599))!=1 || c.Left(t.AddHours(1))!=0 || c.Left(t.AddHours(3))!=0)
            throw new Exception("Rest deadline");
        c.Reset(t.AddHours(3));
        if(c.Left(t.AddHours(3))!=3600) throw new Exception("Rest restart");
        c.Change(0,t); if(c.Left(t)!=-1) throw new Exception("Disabled");
        c.Change(7,t); c.TryNow(); if(c.Left(t)!=0) throw new Exception("Preview");
        c.Reset(t); if(c.Left(t)!=420) throw new Exception("Custom restart");
    }
}

// A separate nonactivating hit target keeps the full title guide click-through.
sealed class RestBadge : Window {
    public const int BadgeWidth=96, BadgeHeight=28;
    public const int WarningSeconds=120;
    readonly TextBlock label=new TextBlock { FontSize=12,FontWeight=FontWeights.SemiBold,
        VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center };
    readonly Border chip=new Border { CornerRadius=new CornerRadius(11) };
    readonly RestClock clock;
    public readonly IntPtr Handle;
    bool due;
    int remaining=-2;
    public RestBadge(RestClock timer) {
        clock=timer;
        WindowStyle=WindowStyle.None; ResizeMode=ResizeMode.NoResize;
        ShowActivated=false; ShowInTaskbar=false; AllowsTransparency=true;
        Background=Brushes.Transparent; Width=MinWidth=MaxWidth=BadgeWidth; Height=MinHeight=MaxHeight=BadgeHeight;
        chip.Child=label; Content=chip;
        Handle=new WindowInteropHelper(this).EnsureHandle();
        Monitor.PassThrough(Handle,true);
        chip.MouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs e) {
            Restart(); e.Handled=true;
        };
    }
    public void Restart() {
        if(!due || clock.Left(DateTime.UtcNow)!=0) return;
        clock.Reset(DateTime.UtcNow);
        Hide();
    }
    Glass glass;
    public void Theme(Glass g) {
        glass=g;
        RefreshSurface();
    }
    void RefreshSurface() {
        StyleBadge(chip,label,glass,remaining);
    }
    internal static void StyleBadge(Border box,TextBlock text,Glass theme,int left) {
        bool warning=left>=0 && left<=WarningSeconds;
        text.FontSize=left==0?14:13;
        text.FontWeight=warning?FontWeights.Bold:FontWeights.SemiBold;
        box.CornerRadius=new CornerRadius(14);
        if(warning) {
            box.BorderThickness=new Thickness(left==0?2:1);
            box.BorderBrush=Brushes.White;
            box.Background=new SolidColorBrush(left==0?Color.FromRgb(255,130,54):Color.FromRgb(255,212,100));
        } else if(theme!=null) theme.Capsule(box);
        else {
            box.BorderThickness=new Thickness(0); box.BorderBrush=null;
            box.Background=Brushes.Transparent;
        }
    }
    public void Update(DateTime now, Brush tint, bool countdown=true) {
        int left=clock.Left(now);
        if(!countdown && left>0) left=-1;
        if(left<0) { if(IsVisible) Hide(); remaining=left; return; }
        if(remaining!=left) {
            remaining=left; due=left==0;
            Monitor.PassThrough(Handle,!due);
            Cursor=due?Cursors.Hand:Cursors.Arrow;
            label.Text=due?"☕ 休息一下":String.Format("☕ {0:00}:{1:00}",left/60,left%60);
            RefreshSurface();
            chip.ToolTip=due?"点击重新计时":null;
        }
        label.Foreground=left<=WarningSeconds?Brushes.Black:tint;
        if(due && SystemParameters.ClientAreaAnimation) {
            double pulse=(1+Math.Cos(now.TimeOfDay.TotalSeconds*Math.PI))/2;
            ((SolidColorBrush)chip.Background).Color=Color.FromRgb(255,(byte)(120+55*pulse),(byte)(45+25*pulse));
        }
    }
    public const int RightInset=166;
    public void Place(IntPtr guide,int x,int y,int width,double scale) {
        if(remaining<0) return;
        int left=x+width-(int)Math.Round((RightInset+BadgeWidth)*scale);
        int top=y+(int)Math.Round(6*scale);
        if(!IsVisible) { Left=left/scale; Top=top/scale; Show(); }
        Monitor.PlaceBadge(Handle,guide,left,top,(int)Math.Round(BadgeWidth*scale),(int)Math.Round(BadgeHeight*scale));
    }
}
