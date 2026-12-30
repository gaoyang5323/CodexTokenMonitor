using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.Threading;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

class Monitor : Window {
    const string family="OpenAI.Codex_2p2nqsd0c76g0";
    [StructLayout(LayoutKind.Sequential)] struct RectI { public int L,T,R,B; }
    delegate bool Visit(IntPtr w,IntPtr state);
    delegate void LocationHandler(IntPtr hook,uint evt,IntPtr window,int obj,int child,uint thread,uint time);
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint first,uint last,IntPtr module,LocationHandler callback,int process,uint thread,uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
    static IntPtr Watch(IntPtr w,LocationHandler callback) {
        int pid;
        uint thread=GetWindowThreadProcessId(w,out pid);
        if(thread==0 || pid==0) return IntPtr.Zero;
        const uint locationChanged=0x800B;
        return SetWinEventHook(locationChanged,locationChanged,IntPtr.Zero,callback,pid,thread,0);
    }
    [DllImport("user32.dll")] static extern bool EnumWindows(Visit visit,IntPtr state);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr w);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr w,out int pid);
    [DllImport("user32.dll")] static extern int GetClassName(IntPtr w,StringBuilder s,int length);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr w,out RectI r);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr w,int i);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr w,int i,int v);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr w);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr w,IntPtr after,int x,int y,int width,int height,uint flags);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr w,int attr,out RectI r,int size);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern int GetPackageFamilyName(IntPtr p,ref uint size,StringBuilder name);
    static bool Match(IntPtr w) {
        if(!IsWindowVisible(w)) return false;
        var cls=new StringBuilder(128);
        GetClassName(w,cls,128);
        if(cls.ToString()!="Chrome_WidgetWin_1") return false;
        int pid; GetWindowThreadProcessId(w,out pid);
        try {
            using(var p=Process.GetProcessById(pid)) {
                var name=new StringBuilder(256); uint size=256;
                return GetPackageFamilyName(p.Handle,ref size,name)==0 && name.ToString()==family;
            }
        } catch(Exception) { return false; }
    }
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr w,uint cmd);
    [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")]
    static extern int GetCloaked(IntPtr w,int attr,out int value,int size);
    static List<IntPtr> Hosts() {
        var found=new List<IntPtr>();
        EnumWindows(delegate(IntPtr w,IntPtr unused) {
            RectI r;
            if(Match(w) && GetWindowRect(w,out r) && (IsIconic(w) || (r.R-r.L>460 && r.B-r.T>300)))
                found.Add(w);
            return true;
        },IntPtr.Zero);
        return found;
    }
    static Border Pill() {
        using(var s=typeof(Monitor).Assembly.GetManifestResourceStream("Pill.xaml"))
            return (Border)System.Windows.Markup.XamlReader.Load(s);
    }
    internal static void PaintQuota(Border bar,double? remaining,bool historical=false) {
        var label=(TextBlock)bar.FindName("Quota");
        string value=remaining.HasValue ? (historical?"旧":"")+remaining.Value.ToString("0.#",CultureInfo.InvariantCulture)+"%" : "待测";
        if(label.Text==value) return;
        label.Text=value;
        var arc=(System.Windows.Shapes.Path)bar.FindName("QuotaArc");
        double fraction=remaining.GetValueOrDefault()/100;
        if(fraction<=0) { arc.Data=null; return; }
        if(fraction>=1) { arc.Data=new EllipseGeometry(new Point(7,7),6,6); return; }
        var path=new StreamGeometry();
        double angle=2*Math.PI*fraction;
        using(var pen=path.Open()) {
            pen.BeginFigure(new Point(7,1),false,false);
            pen.ArcTo(new Point(7+6*Math.Sin(angle),7-6*Math.Cos(angle)),new Size(6,6),
                0,fraction>0.5,SweepDirection.Clockwise,true,false);
        }
        path.Freeze();
        arc.Data=path;
    }
    static void Paint(Border bar,Usage data) {
        PaintQuota(bar,data.RemainingPercent,data.HistoricalQuota);
        double speed=data.Speed;
        var rate=(TextBlock)bar.FindName("Rate");

        rate.Text=speed>0 ? speed.ToString(speed>=1000?"0":"0.0",CultureInfo.InvariantCulture) : "待测";
        ((TextBlock)bar.FindName("Delay")).Text=data.First<0 ? "待测" :
            data.First.ToString(data.First>=100?"0":"0.0",CultureInfo.InvariantCulture)+"s";
    }
    readonly Border bar=Pill();
    readonly Border frame;
    static Border TitleFrame(Border content) {
        content.HorizontalAlignment=HorizontalAlignment.Center;
        content.VerticalAlignment=VerticalAlignment.Center;
        return new Border { Child=Glass.Row(content), SnapsToDevicePixels=true, BorderBrush=(Brush)new BrushConverter().ConvertFromString(ColorSettings.Blue) };
    }
    internal static void PassThrough(IntPtr w,bool pass) {
        int style=GetWindowLong(w,-20)|0x08000000|0x80;
        SetWindowLong(w,-20,pass ? style|0x20 : style&~0x20);
    }
    internal static void PlaceBadge(IntPtr w, IntPtr guide,int x,int y,int width,int height) {
        var above=GetWindow(guide,3);
        RectI r;
        if(above==w && GetWindowRect(w,out r) && r.L==x && r.T==y && r.R-r.L==width && r.B-r.T==height) return;
        if(above!=IntPtr.Zero && (GetWindowLong(above,-20)&8)!=0) above=IntPtr.Zero;
        SetWindowPos(w,above==w?IntPtr.Zero:above,x,y,width,height,above==w?0x214u:0x210u);
    }
    static DateTime Opened(IntPtr w) {
        int pid; GetWindowThreadProcessId(w,out pid);
        try { using(var proc=Process.GetProcessById(pid)) return proc.StartTime.ToUniversalTime(); }
        catch(Exception) { return DateTime.UtcNow; }
    }
    [DllImport("oleacc.dll")]
    static extern int AccessibleObjectFromWindow(IntPtr host,uint objectId,ref Guid iid,
        [MarshalAs(UnmanagedType.Interface)] out Accessibility.IAccessible root);

    // Electron exports the selected conversation as the document name. Stop at
    // the document boundary so we never inspect its messages or sidebar.
    internal static string DocumentTitle(IntPtr host) {
        try {
            var iid=typeof(Accessibility.IAccessible).GUID;
            Accessibility.IAccessible root;
            if(AccessibleObjectFromWindow(host,0xfffffffc,ref iid,out root)==0) {
                int count=100;
                var title=FindDocument(root,0,ref count);
                if(!String.IsNullOrWhiteSpace(title)) return title;
            }
        } catch(COMException) { }
        // Chromium may expose an empty MSAA document until a UIA client requests it.
        try {
            int budget=100;
            return FindDocument(AutomationElement.FromHandle(host),0,ref budget);
        } catch(COMException) { return null; }
        catch(ElementNotAvailableException) { return null; }
    }
    static string FindDocument(Accessibility.IAccessible node,int depth,ref int budget) {
        if(node==null || depth>16 || --budget<0) return null;
        if((int)node.get_accRole(0)==15) return node.get_accName(0)??"";
        int count=Math.Min(24,node.accChildCount);
        for(int i=1;i<=count && budget>0;i++) {
            var title=FindDocument(node.get_accChild(i) as Accessibility.IAccessible,depth+1,ref budget);
            if(title!=null) return title;
        }
        return null;
    }
    static string FindDocument(AutomationElement node,int depth,ref int budget) {
        if(node==null || depth>16 || --budget<0) return null;
        if(node.Current.ControlType==ControlType.Document) return node.Current.Name;
        var walker=TreeWalker.RawViewWalker;
        var child=walker.GetFirstChild(node);
        for(int i=0;i<24 && child!=null && budget>0;i++) {
            string title=FindDocument(child,depth+1,ref budget);
            if(title!=null) return title;
            child=walker.GetNextSibling(child);
        }
        return null;
    }
    sealed class Manager {
        readonly Sessions sessions=new Sessions();
        readonly DispatcherTimer tick=new DispatcherTimer();
        readonly Dictionary<IntPtr,Monitor> views=new Dictionary<IntPtr,Monitor>();
        readonly ColorSettings colors;
        DateTime seen=DateTime.UtcNow,check,read;
        bool attached,busy;
        IntPtr active;

        DateTime nextNotice;
        ResetNotice notice,xNotice;
        readonly ResetNotice[] extra=new ResetNotice[5];
        DateTime nextStatus,nextChanges,nextAccount;
        int accountIndex;
        void Poll(int slot,Func<ResetNotice> fetch) {
            ThreadPool.QueueUserWorkItem(delegate {
                var value=fetch();
                tick.Dispatcher.BeginInvoke(new Action(delegate { extra[slot]=value; }));
            });
        }
        void PollSources(DateTime now) {
            if(now>=nextStatus) {
                nextStatus=now.AddMinutes(15);
                Poll(3,()=>OfficialSources.Fetch(OfficialSources.Status));
            }
            if(now>=nextChanges) {
                nextChanges=now.AddHours(6);
                Poll(4,()=>OfficialSources.Fetch(OfficialSources.Changes));
            }
            if(nextAccount==default(DateTime)) nextAccount=now.AddMinutes(3);
            if(now>=nextAccount) {
                int slot=accountIndex;
                accountIndex=(slot+1)%OfficialSources.Accounts.Length;
                nextAccount=now.AddMinutes(5);
                Poll(slot,()=>XMonitor.Fetch(OfficialSources.Accounts[slot]));
            }
        }
        void UpdateTimes(DateTime now) {
            var toolbar=colors.Content;
            if(toolbar.ShowNotice) PollSources(now);
            if(toolbar.ShowNotice && now>=nextNotice) {
                nextNotice=now.AddMinutes(15);
                ThreadPool.QueueUserWorkItem(delegate {
                    var result=ResetNotice.Fetch();
                    tick.Dispatcher.BeginInvoke(new Action(delegate { notice=result; }));
                });
                ThreadPool.QueueUserWorkItem(delegate {
                    var result=XMonitor.Fetch();
                    tick.Dispatcher.BeginInvoke(new Action(delegate { xNotice=result; }));
                });
            }
            var newest=xNotice;
            foreach(var candidate in extra)
                if(candidate!=null && (newest==null || candidate.Posted>newest.Posted)) newest=candidate;
            var next=ResetNotice.Resolve(notice,newest,now);
            string official=next==null ? "" : next.Label(now);
            if(toolbar.Official==official) return;
            toolbar.Official=official;
            foreach(var view in views.Values) view.lastWidth=0;
        }
        readonly Integration startup;
        public Manager(ColorSettings settings,Integration integration) {
            startup=integration;
            colors=settings;

            colors.Changed+=RefreshColors;
            colors.LayoutChanged+=delegate {
                foreach(var v in views.Values) v.lastWidth=0;
            };
            tick.Interval=TimeSpan.FromMilliseconds(100);
            tick.Tick+=Tick; tick.Start();
        }
        void RefreshColors() {
            foreach(var v in views.Values) colors.Style(v.bar,v.frame,v.badge);
        }
        void Tick(object sender,EventArgs e) {
            var now=DateTime.UtcNow;
            var fg=GetForegroundWindow();
            if(now>=check || active!=fg) {
                active=fg; check=now.AddMilliseconds(800);
                var hosts=Hosts();
                foreach(var old in views.Keys.Except(hosts).ToArray()) {
                    views[old].Close(); views.Remove(old);
                }
                foreach(var host in hosts) {
                    if(views.ContainsKey(host)) continue;
                    if(!attached) colors.Clock.Reset(Opened(host));
                    var v=new Monitor(colors.Clock,colors.Content);
                    views.Add(host,v);
                    v.Track(host);
                    colors.Style(v.bar,v.frame,v.badge);
                }
                tick.Interval=TimeSpan.FromMilliseconds(hosts.Count>0 ? 100 : 1000);
                if(hosts.Count>0) { seen=now; attached=true; }
                else if(startup.Enabled) { attached=false; return; }
                else if((now-seen).TotalSeconds>(attached?3:45)) {
                    tick.Stop(); Application.Current.Shutdown(); return;
                }
            }
            foreach(var pair in views) pair.Value.Sync(pair.Key,fg);
            if(busy || now<read || !views.Values.Any(v=>v.IsVisible)) return;
            read=now.AddSeconds(1); busy=true;
            var targets=views.Where(p=>p.Value.IsVisible).ToArray();
            ThreadPool.QueueUserWorkItem(delegate {
                var data=new Dictionary<IntPtr,Usage>();
                bool ready=false;
                try { sessions.RefreshIndex(); ready=true; }
                catch(Exception) { /* Missing or locked index: clear stale readings below. */ }
                if(ready) foreach(var pair in targets) {
                    try { data[pair.Key]=sessions.ForTitle(DocumentTitle(pair.Key)); }
                    catch(Exception) { /* A closing window must not interrupt the others. */ }
                }
                tick.Dispatcher.BeginInvoke(new Action(delegate {
                    var stamp=DateTime.UtcNow;
                    UpdateTimes(stamp);
                    foreach(var pair in targets) {
                        Monitor view;
                        Usage value;
                        if(views.TryGetValue(pair.Key,out view) && view==pair.Value)
                            view.Display(data.TryGetValue(pair.Key,out value)?value:new Usage(),stamp);
                    }
                    busy=false;
                }));
            });
        }
    }
    IntPtr hwnd;
    int lastX=int.MinValue,lastY,lastWidth,lastHeight;
    readonly LocationHandler onLocation;
    IntPtr hook,watched;
    void Track(IntPtr w) {
        if(w==watched && (w==IntPtr.Zero || hook!=IntPtr.Zero)) return;
        if(hook!=IntPtr.Zero) UnhookWinEvent(hook);
        watched=w;
        hook=w==IntPtr.Zero ? IntPtr.Zero : Watch(w,onLocation);
    }
    void Moved(IntPtr source,uint evt,IntPtr w,int obj,int child,uint thread,uint time) {
        // Out-of-context events arrive on the WPF thread. Ignore child controls.
        if(source==hook && w==watched && obj==0 && child==0 && IsVisible &&
            IsWindowVisible(w) && !IsIconic(w)) Align(w);
    }
    readonly RestBadge badge;
    string personalTime="待更新";
    void Display(Usage data,DateTime now) {
        Paint(bar,data);
        string value=data.ResetUtc>now ? ResetNotice.Local(data.ResetUtc,now) : "待更新";
        if(data.HasRecovery(now)) value="疑似恢复 · "+value;
        if(personalTime!=value) { personalTime=value; lastWidth=0; }
    }
    readonly Toolbar toolbar;
    Monitor(RestClock clock=null,Toolbar content=null) {
        toolbar=content ?? new Toolbar();
        if(clock!=null) badge=new RestBadge(clock);
        WindowStyle=WindowStyle.None; ResizeMode=ResizeMode.NoResize;
        ShowActivated=false; ShowInTaskbar=false; AllowsTransparency=true;
        Background=Brushes.Transparent; Topmost=false; IsHitTestVisible=false;
        frame=TitleFrame(bar);
        Content=frame; Width=bar.Width; Height=32;
        Paint(bar,new Usage());
        hwnd=new WindowInteropHelper(this).EnsureHandle();
        SetWindowLong(hwnd,-20,GetWindowLong(hwnd,-20)|0x08000000|0x20|0x80);
        onLocation=Moved;
        Closed+=delegate { Track(IntPtr.Zero); if(badge!=null) badge.Close(); };
        IsVisibleChanged+=delegate { if(!IsVisible && badge!=null) badge.Hide(); };
    }
    void Sync(IntPtr host,IntPtr foreground) {
        int cloaked;
        if(!IsWindowVisible(host) || IsIconic(host) ||
           (GetCloaked(host,14,out cloaked,4)==0 && cloaked!=0)) {
            if(IsVisible) Hide();
            return;
        }
        double alpha=host==foreground ? 1.0 : 0.55;
        if(frame.BorderBrush.Opacity!=alpha) {
            var brush=frame.BorderBrush.Clone();
            brush.Opacity=alpha;
            frame.BorderBrush=brush;
        }
        if(badge!=null) badge.Update(DateTime.UtcNow,((TextBlock)bar.FindName("Rate")).Foreground,toolbar.Countdown);
        Align(host);
        if(!IsVisible) return;
        // Stay immediately above this host, below any windows covering it.
        IntPtr above=GetWindow(host,3); // GW_HWNDPREV
        if(above==hwnd) return;
        if(above!=IntPtr.Zero && (GetWindowLong(above,-20)&8)!=0) above=IntPtr.Zero;
        SetWindowPos(hwnd,above,0,0,0,0,0x213);
        if(badge!=null) badge.Place(hwnd,lastX,lastY,lastWidth,GetDpiForWindow(host)/96.0);
    }
    [DllImport("user32.dll")]
    static extern IntPtr SendMessageTimeout(IntPtr host,uint msg,IntPtr wp,IntPtr lp,uint flags,uint timeout,out IntPtr result);
    [DllImport("user32.dll")]
    static extern bool SetProcessDpiAwarenessContext(IntPtr context);

    // WM_NCHITTEST reports HTCAPTION only on draggable space, excluding native
    // controls and Electron's no-drag regions (including the search box).
    internal static bool Caption(IntPtr host,int x,int y) {
        IntPtr hit;
        int point=(x & 0xffff) | (y<<16);
        return SendMessageTimeout(host,0x84,IntPtr.Zero,new IntPtr(point),2,20,out hit)!=IntPtr.Zero && hit.ToInt32()==2;
    }
    internal static Rect FreeSpan(int width,double scale,Func<int,int,bool> caption) {
        int step=(int)Math.Ceiling(16*scale),start=-1;
        int middle=(int)Math.Round(18*scale),bottom=(int)Math.Round(30*scale);
        Rect best=new Rect();
        for(int x=step;x<width;x+=step) {
            if(!caption(x,middle) || !caption(x,bottom)) { start=-1; continue; }
            if(start<0) start=x;
            if(x-start>best.Width) best=new Rect(start,Math.Round(2*scale),x-start,Math.Round(32*scale));
        }
        return best;
    }
    Rect span;
    int probeWidth;
    double probeScale;
    DateTime nextProbe;
    bool testWindow;
    void Align(IntPtr fg) {
        RectI r;
        if(DwmGetWindowAttribute(fg,9,out r,16)!=0 && !GetWindowRect(fg,out r)) {
            if(IsVisible) Hide(); return;
        }
        double scale=GetDpiForWindow(fg)/96.0;
        if(scale<=0 || r.R-r.L<460*scale || r.B-r.T<320*scale) { if(IsVisible) Hide(); return; }
        if(probeWidth!=r.R-r.L || scale!=probeScale || DateTime.UtcNow>=nextProbe) {
            probeWidth=r.R-r.L; probeScale=scale;
            bool timedOut=false;
            var timer=Stopwatch.StartNew();
            span=FreeSpan(probeWidth,scale,delegate(int dx,int dy) {
                if(testWindow) return true;
                if(timer.ElapsedMilliseconds>45) { timedOut=true; return false; }
                return Caption(fg,r.L+dx,r.T+dy);
            });
            if(timedOut) span=new Rect();
            nextProbe=DateTime.UtcNow.AddMilliseconds(400);
        }
        if(span.Width<112*scale) { if(IsVisible) Hide(); return; }
        int x=r.L+(int)span.X,y=r.T+(int)span.Y;
        int width=(int)span.Width,height=(int)span.Height;
        // WPF and the shell can resize a layered window without moving its host.
        RectI actual;
        bool resize=!IsVisible || width!=lastWidth || height!=lastHeight ||
            !GetWindowRect(hwnd,out actual) || actual.R-actual.L!=width || actual.B-actual.T!=height ||
            actual.L!=x || actual.T!=y;
        if(resize || x!=lastX || y!=lastY) {
            if(resize) {
                frame.BorderThickness=new Thickness(0);
                toolbar.Layout(bar,width/scale,scale,personalTime,true);
                Glass.LayoutTint(Glass.Surface(frame),bar);
            }
            if(!IsVisible) { Left=x/scale; Top=y/scale; Show(); }
            // During translation, leave size, activation and Z order alone.
            if(SetWindowPos(hwnd,IntPtr.Zero,x,y,width,height,resize ? 0x14u : 0x15u)) {
                lastX=x; lastY=y; lastWidth=width; lastHeight=height;
            }
        }
        if(badge!=null) badge.Place(hwnd,x,y,width,scale);
    }
    static void Launch() {
        Process.Start("explorer.exe",@"shell:AppsFolder\"+family+"!App");
    }
    // Exercise real Windows move notifications without touching a user window.
    static void TestPair() {
        var first=new Window { WindowStyle=WindowStyle.None, ShowActivated=false,
            ShowInTaskbar=false, AllowsTransparency=true, Opacity=0, Width=900,Height=500,
            Left=-10000,Top=-10000 };
        var second=new Window { WindowStyle=WindowStyle.None, ShowActivated=false,
            ShowInTaskbar=false, AllowsTransparency=true, Opacity=0, Width=850,Height=450,
            Left=-10500,Top=-9900 };
        first.Show(); second.Show();
        var a=new WindowInteropHelper(first).Handle;
        var b=new WindowInteropHelper(second).Handle;
        var clock=new RestClock(60);
        clock.Start(DateTime.UtcNow);
        var one=new Monitor(clock) {Opacity=0,testWindow=true};
        var two=new Monitor(clock) {Opacity=0,testWindow=true};
        try {
            var custom=Glass.Custom("#0A87F7");
            Glass.Themes[0].Paint(one.bar,one.frame,null);
            one.badge.Theme(Glass.Themes[0]);
            custom.Paint(two.bar,two.frame,null);
            two.badge.Theme(custom);
            one.Sync(a,a); two.Sync(b,a);
            if(one.frame.BorderThickness!=new Thickness(0) || two.frame.BorderThickness!=new Thickness(0)) throw new Exception("Visible title border");
            if(!one.IsVisible || !two.IsVisible || one.frame.BorderBrush.Opacity!=1 ||
               two.frame.BorderBrush.Opacity!=0.55) throw new Exception("Pair visibility or focus");
            if(GetWindow(a,3)!=one.hwnd || GetWindow(b,3)!=two.hwnd) throw new Exception("Window stacking");
            if(!one.badge.IsVisible || !two.badge.IsVisible || (GetWindowLong(one.badge.Handle,-20)&32)==0)
                throw new Exception("Countdown pass-through");
            // A shell restore must not turn an overlay into a full-window panel.
            SetWindowPos(one.badge.Handle,IntPtr.Zero,-12000,-12000,1945,1105,0x14);
            SetWindowPos(one.hwnd,IntPtr.Zero,-12000,-12000,1945,1105,0x14);
            one.Sync(a,a);
            RectI recovered;
            double scale=GetDpiForWindow(a)/96.0;
            if(!GetWindowRect(one.badge.Handle,out recovered) ||
               recovered.R-recovered.L!=Math.Round(RestBadge.BadgeWidth*scale) ||
               recovered.B-recovered.T!=Math.Round(RestBadge.BadgeHeight*scale) ||
               !GetWindowRect(one.hwnd,out recovered) || recovered.B-recovered.T!=Math.Round(32*scale))
                throw new Exception("Overlay size recovery");
            clock.TryNow();
            one.Sync(a,a); two.Sync(b,a);
            if((GetWindowLong(one.badge.Handle,-20)&32)!=0 || (GetWindowLong(two.badge.Handle,-20)&32)!=0 ||
                (GetWindowLong(one.hwnd,-20)&32)==0) throw new Exception("Reminder click target");
            one.badge.Restart();
            one.Sync(a,a); two.Sync(b,a);
            if(clock.Left(DateTime.UtcNow)<3598 || (GetWindowLong(two.badge.Handle,-20)&32)==0)
                throw new Exception("Shared restart");
            int x=one.lastX,y=two.lastY;
            SetWindowPos(a,IntPtr.Zero,-11100,-11300,0,0,0x15);
            one.Sync(a,b); two.Sync(b,b);
            if(one.lastX==x || two.lastY!=y || two.frame.BorderBrush.Opacity!=1)
                throw new Exception("Independent movement");
            first.Hide(); one.Sync(a,b);
            if(one.IsVisible || one.badge.IsVisible || !two.IsVisible || !two.badge.IsVisible) throw new Exception("Independent hide");
            first.Show(); one.Sync(a,b);
            if(!one.IsVisible || !two.IsVisible) throw new Exception("Independent restore");
        } finally { one.Close(); two.Close(); first.Close(); second.Close(); }
    }
    static int TestMotion() {
        var test=new Window { WindowStyle=WindowStyle.None, ShowActivated=false,
            ShowInTaskbar=false, AllowsTransparency=true, Opacity=0, Width=800,Height=400,
            Left=-12000,Top=-12000 };
        test.Show();
        IntPtr w=new WindowInteropHelper(test).Handle;
        int hits=0;
        LocationHandler callback=delegate(IntPtr h,uint evt,IntPtr win,int obj,int child,uint thread,uint time) {
            if(win==w && obj==0 && child==0) hits++;
        };
        IntPtr handle=Watch(w,callback);
        try {
            int passed=0;
            for(int i=1;i<=12;i++) {
                int before=hits;
                SetWindowPos(w,IntPtr.Zero,-12000+i*12,-12000+i*7,0,0,0x15);
                var timer=Stopwatch.StartNew();
                while(hits==before && timer.ElapsedMilliseconds<100) {
                    Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background,new Action(delegate {}));
                    Thread.Sleep(1);
                }
                if(hits>before) passed++;
            }
            File.WriteAllText("motion-test.txt","Pair passed. Move events: "+passed+"/12");
            return passed==12 ? 0 : 1;
        } finally { UnhookWinEvent(handle); GC.KeepAlive(callback); test.Close(); }
    }
    [STAThread] static int Main(string[] args) {
        AppContext.SetSwitch("Switch.System.Windows.DoNotScaleForDpiChanges",false);
        SetProcessDpiAwarenessContext(new IntPtr(-4)); // Per-monitor v2
        string mode=args.Length==0?"":args[0];
        if(mode=="--test-motion") {
            try { TestPair(); return TestMotion(); }
            catch(Exception ex) { File.WriteAllText("motion-test.txt",ex.ToString()); return 1; }
        }
        if(mode=="--test" || mode=="--ci") {
            try {
                ToolbarTests.Run(Pill());
                Glass.Preview(Pill);
                Integration.Test(); UsageTests.Run(); RestClock.Test();
                foreach(var theme in Glass.Themes) using(var tray=ColorSettings.MakeIcon(theme))
                    if(tray.Handle==IntPtr.Zero) throw new Exception("Invalid tray icon");
                var data=mode=="--ci" ? new Usage{Seconds=20,Output=1370,First=1.8} : new Sessions().Latest();
                if(data.Updated==DateTime.MinValue && mode=="--test") throw new Exception("No session");
                var sample=Pill();
                Paint(sample,new Usage{Seconds=20,Output=1370,First=1.8});
                PaintQuota(sample,100);
                if(!(((System.Windows.Shapes.Path)sample.FindName("QuotaArc")).Data is EllipseGeometry)) throw new Exception("Full ring");
                PaintQuota(sample,0);
                if(((System.Windows.Shapes.Path)sample.FindName("QuotaArc")).Data!=null) throw new Exception("Empty ring");
                var preview=TitleFrame(sample);
                ColorSettings.Apply(sample,preview,"#221144","#123456");
                Paint(sample,new Usage{Seconds=20,Output=1370,First=1.8});
                if(preview.BorderBrush.ToString()!="#FF123456" || ((TextBlock)sample.FindName("Rate")).Foreground.ToString()!="#FF221144") throw new Exception("Custom color mismatch");
                ColorSettings.Apply(sample,preview,ColorSettings.Purple,ColorSettings.Blue);
                if(preview.BorderThickness!=new Thickness(0)) throw new Exception("Title border");
                preview.Measure(new Size(800,40)); preview.Arrange(new Rect(0,0,800,40)); preview.UpdateLayout();
                var bmp=new RenderTargetBitmap(800,40,96,96,PixelFormats.Pbgra32);
                bmp.Render(preview);
                var pixels=new byte[800*40*4];
                bmp.CopyPixels(pixels,3200,0);
                for(int y=0;y<40;y++) for(int x=0;x<800;x++) {
                    if(x>258 && x<542 && y>2 && y<37) continue;
                    int index=4*(800*y+x);
                    if(pixels[index+3]!=0) throw new Exception("Unexpected title border");
                }
                var png=new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bmp));
                using(var f=File.Create("preview.png")) png.Save(f);
                Paint(sample,data);
                File.WriteAllText("test.txt","Window="+Hosts().Count+" Start="+data.Start.ToString("o")+" First="+data.First+
                    " Rate="+((TextBlock)sample.FindName("Rate")).Text+" Label="+((TextBlock)sample.FindName("Delay")).Text+" "+data.Quota);
                return 0;
            } catch(Exception ex) { File.WriteAllText("test.txt",ex.ToString()); return 1; }
        }
        bool created;
        using(var guard=new Mutex(true,@"Local\CodexTokenMonitor_v1",out created)) {
            if(mode=="" && Hosts().Count==0) Launch();
            if(!created) return 0;
            var app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var startup=new Integration(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CodexTokenMonitor"),
                Environment.GetFolderPath(Environment.SpecialFolder.Startup));
            if(mode=="--watch" && !startup.Enabled) return 0;
            using(var colors=new ColorSettings(startup,mode=="")) {
                var manager=new Manager(colors,startup);
                int result=app.Run();
                GC.KeepAlive(manager);
                return result;
            }
        }
    }
}
