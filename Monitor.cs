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
    [StructLayout(LayoutKind.Sequential)] struct GuiInfo {
        public int size,flags;
        public IntPtr active,focus,capture,menuOwner,moveSize,caret;
        public RectI caretBounds;
    }
    [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint thread,ref GuiInfo info);
    static bool InMoveLoop(IntPtr host) {
        int pid;
        uint thread=GetWindowThreadProcessId(host,out pid);
        var info=new GuiInfo { size=Marshal.SizeOf(typeof(GuiInfo)) };
        return thread!=0 && GetGUIThreadInfo(thread,ref info) && (info.flags & 2)!=0; // GUI_INMOVESIZE
    }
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
    internal static void PlaceBadge(IntPtr w,IntPtr guide,int x,int y,int width,int height,bool moving) {
        if(moving) { SetWindowPos(w,IntPtr.Zero,x,y,0,0,0x215); return; }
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
            foreach(var view in views.Values) view.layoutDirty=true;
        }
        readonly Integration startup;
        public Manager(ColorSettings settings,Integration integration) {
            startup=integration;
            colors=settings;

            colors.Changed+=RefreshColors;
            colors.LayoutChanged+=delegate {
                foreach(var v in views.Values) v.layoutDirty=true;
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
    bool layoutDirty;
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
            IsWindowVisible(w) && !IsIconic(w)) Align(w,true);
    }
    readonly RestBadge badge;
    string personalTime="待更新";
    void Display(Usage data,DateTime now) {
        Paint(bar,data);
        string value=data.ResetUtc>now ? ResetNotice.Local(data.ResetUtc,now) : "待更新";
        if(data.HasRecovery(now)) value="疑似恢复 · "+value;
        if(personalTime!=value) { personalTime=value; layoutDirty=true; }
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
    }
    void StackAbove(IntPtr host) {
        // Place the guide before the badge, once per sync, never during translation.
        IntPtr above=GetWindow(host,3); // GW_HWNDPREV
        if(above==hwnd) return;
        if(above!=IntPtr.Zero && (GetWindowLong(above,-20)&8)!=0) above=IntPtr.Zero;
        SetWindowPos(hwnd,above,0,0,0,0,0x213);
    }
    [DllImport("user32.dll")]
    static extern IntPtr SendMessageTimeout(IntPtr host,uint msg,IntPtr wp,IntPtr lp,uint flags,uint timeout,out IntPtr result);
    [DllImport("user32.dll")]
    static extern bool SetProcessDpiAwarenessContext(IntPtr context);

    // WM_NCHITTEST reports HTCAPTION only on draggable space, excluding native
    // controls and Electron's no-drag regions (including the search box).
    static bool? Caption(IntPtr host,int x,int y) {
        IntPtr hit;
        int point=(x & 0xffff) | (y<<16);
        if(SendMessageTimeout(host,0x84,IntPtr.Zero,new IntPtr(point),2,20,out hit)==IntPtr.Zero) return null;
        return hit.ToInt32()==2;
    }
    internal static Rect FreeSpan(int width,double scale,Func<int,int,bool?> caption) {
        int step=(int)Math.Ceiling(16*scale),start=-1;
        int middle=(int)Math.Round(18*scale),bottom=(int)Math.Round(30*scale);
        Rect best=new Rect();
        for(int x=step;x<width;x+=step) {
            bool? free=caption(x,middle);
            if(free==true) free=caption(x,bottom);
            // Rect.Empty means the scan was interrupted. A zero-width rectangle
            // means a complete scan found no safe title area.
            if(!free.HasValue) return Rect.Empty;
            if(!free.Value) { start=-1; continue; }
            if(start<0) start=x;
            if(x-start>best.Width) best=new Rect(start,Math.Round(2*scale),x-start,Math.Round(32*scale));
        }
        return best;
    }
    // Electron can report offscreen message controls as no-drag islands while
    // scrolling. Check only the geometry of controls intersecting the title strip.
    sealed class HeaderControls {
        readonly Rect strip;
        readonly List<Rect> occupied=new List<Rect>();
        bool menu,buttons;
        int budget=80;
        internal HeaderControls(Rect strip) { this.strip=strip; }

        // Layout groups can span most of the window while their only visible
        // children are below the header. Only reserve actual visible controls.
        internal bool Collect(ControlType type,Rect box,bool document,bool offscreen) {
            if(document) {
                if(!box.IntersectsWith(strip)) return false;
                if(type==ControlType.Document || type==ControlType.Group || type==ControlType.Pane)
                    return true;
                if(offscreen) return false;
                double middle=strip.Top+strip.Height/2;
                bool input=type==ControlType.Edit || type==ControlType.ComboBox;
                if(!input && (box.Top>middle || box.Bottom<middle || box.Height>strip.Height*2))
                    return false;
                if(type==ControlType.MenuBar) menu=true;
                occupied.Add(box);
                return false;
            }
            if(type==ControlType.Pane && !offscreen && box.IntersectsWith(strip) &&
               box.Width<strip.Width/2 && box.Right>=strip.Right-strip.Height/4 && box.Height<=strip.Height*2) {
                buttons=true;
                occupied.Add(box);
                return false;
            }
            return true;
        }
        void Visit(AutomationElement node,bool document,int depth) {
            if(node==null || --budget<0) return;
            if(depth>18) { budget=0; return; }
            var type=node.Current.ControlType;
            document|=type==ControlType.Document;
            var box=node.Current.BoundingRectangle;
            bool container=type==ControlType.Document || type==ControlType.Group || (document && type==ControlType.Pane);
            bool offscreen=!container && box.IntersectsWith(strip) && node.Current.IsOffscreen;
            if(!Collect(type,box,document,offscreen)) return;
            var walker=TreeWalker.RawViewWalker;
            var child=walker.GetFirstChild(node);
            while(child!=null && budget>0) {
                Visit(child,document,depth+1);
                child=walker.GetNextSibling(child);
            }
        }
        internal static Rect Read(IntPtr host,int left,int top,int width,double scale) {
            var header=new HeaderControls(new Rect(left,top+2*scale,width,32*scale));
            try {
                header.Visit(AutomationElement.FromHandle(host),false,0);
            } catch(COMException) { return Rect.Empty; }
            catch(ElementNotAvailableException) { return Rect.Empty; }
            catch(InvalidOperationException) { return Rect.Empty; }
            catch(TimeoutException) { return Rect.Empty; }
            catch(ArgumentException) { return Rect.Empty; }
            return header.Available(scale);
        }
        internal Rect Available(double scale) {
            if(!menu || !buttons || budget<=0) return Rect.Empty;
            return BetweenControls((int)strip.Left,(int)strip.Width,scale,occupied);
        }
        internal static Rect BetweenControls(int left,int width,double scale,List<Rect> occupied) {
            return FreeSpan(width,scale,(x,y)=>!occupied.Exists(box=>box.Left<=left+x && left+x<=box.Right));
        }
    }

    Rect span,pendingSpan;
    int probeWidth,probeX,probeY,revision,misses;
    double probeScale;
    DateTime nextProbe,nextHeaderCheck;
    bool probing;
    Func<int,int,bool?> testCaption;
    Func<Rect> testHeader;

    void RefreshSpan(IntPtr host,RectI bounds,double scale,bool moving) {
        int width=bounds.R-bounds.L;
        var now=DateTime.UtcNow;
        if(probeWidth!=width || probeScale!=scale) {
            probeWidth=width; probeScale=scale;
            span=pendingSpan=new Rect(); misses=0; revision++;
            nextHeaderCheck=nextProbe=now;
        } else if(probeX!=bounds.L || probeY!=bounds.T) {
            // Screen coordinates captured by an in-flight scan are now obsolete.
            revision++;
            nextProbe=now.AddMilliseconds(150);
        }
        probeX=bounds.L; probeY=bounds.T;
        if(moving || probing || now<nextProbe) return;
        // A sibling being dragged can occupy this same host thread.
        if(IsVisible && InMoveLoop(host)) return;
        probing=true;
        int version=revision;
        var caption=testCaption;
        var previous=span;
        var header=testHeader;
        bool recheck=now>=nextHeaderCheck;
        // All Codex windows can share one UI thread. Never wait for it on the
        // overlay dispatcher, even while scanning a stationary background host.
        ThreadPool.QueueUserWorkItem(delegate {
            var timer=Stopwatch.StartNew();
            var result=FreeSpan(width,scale,caption ?? delegate(int dx,int dy) {
                if(timer.ElapsedMilliseconds>100) return null;
                return Caption(host,bounds.L+dx,bounds.T+dy);
            });
            // A fallback span is not evidence that UI Automation has recovered.
            // Retry unverified bounds even when hit testing keeps returning them.
            bool check=!result.IsEmpty && result.Width>0 && (result!=previous || recheck);
            var visible=Rect.Empty;
            if(check) {
                visible=header!=null ? header() : HeaderControls.Read(host,bounds.L,bounds.T,width,scale);
                if(!visible.IsEmpty) result=visible;
            }
            Dispatcher.BeginInvoke(new Action(delegate {
                probing=false;
                RectI current;
                if(watched!=host || revision!=version || !Bounds(host,out current) ||
                   current.L!=bounds.L || current.T!=bounds.T || current.R!=bounds.R ||
                   GetDpiForWindow(host)/96.0!=scale || (IsVisible && InMoveLoop(host))) return;
                if(check) nextHeaderCheck=visible.IsEmpty ? DateTime.MinValue : DateTime.UtcNow.AddSeconds(2);
                // During an accessibility tree rebuild, require a second matching
                // scan before shifting. A fully obstructed strip hides immediately.
                if(check && visible.IsEmpty && previous.Width>0 && result!=previous && result!=pendingSpan) {
                    pendingSpan=result;
                    nextProbe=DateTime.UtcNow;
                    return;
                }
                pendingSpan=new Rect();
                if(!result.IsEmpty) {
                    span=result;
                    misses=0;
                } else if(++misses>=3) span=new Rect();
                nextProbe=DateTime.UtcNow.AddMilliseconds(result.IsEmpty?200:400);
            }));
        });
    }
    static bool Bounds(IntPtr host,out RectI r) {
        return DwmGetWindowAttribute(host,9,out r,16)==0 || GetWindowRect(host,out r);
    }
    void Align(IntPtr host,bool moving=false) {
        RectI r;
        if(!Bounds(host,out r)) return;
        double scale=GetDpiForWindow(host)/96.0;
        if(scale<=0) return;
        if(r.R-r.L<460*scale || r.B-r.T<320*scale) { if(IsVisible && !moving) Hide(); return; }
        RefreshSpan(host,r,scale,moving);
        if(span.Width<112*scale) { if(IsVisible && !moving) Hide(); return; }
        int x=r.L+(int)span.X,y=r.T+(int)span.Y;
        int width=(int)span.Width,height=(int)span.Height;
        // A translation must not remeasure text, regenerate gradients or raise
        // either overlay above a different window.
        if(moving) {
            if(width!=lastWidth || height!=lastHeight || (x==lastX && y==lastY)) return;
            if(SetWindowPos(hwnd,IntPtr.Zero,x,y,0,0,0x215)) {
                lastX=x; lastY=y;
                if(badge!=null && badge.IsVisible) badge.Place(hwnd,x,y,width,scale,true);
            }
            return;
        }
        RectI actual;
        bool known=GetWindowRect(hwnd,out actual);
        bool resize=!IsVisible || width!=lastWidth || height!=lastHeight || !known ||
            actual.R-actual.L!=width || actual.B-actual.T!=height;
        if(resize || layoutDirty) {
            toolbar.Layout(bar,width/scale,scale,personalTime,true);
            Glass.LayoutTint(Glass.Surface(frame),bar);
            layoutDirty=false;
        }
        if(resize || actual.L!=x || actual.T!=y || x!=lastX || y!=lastY) {
            if(!IsVisible) { Left=x/scale; Top=y/scale; Show(); }
            if(!SetWindowPos(hwnd,IntPtr.Zero,x,y,width,height,resize ? 0x214u : 0x215u)) return;
            lastX=x; lastY=y; lastWidth=width; lastHeight=height;
        }
        StackAbove(host);
        if(badge!=null) badge.Place(hwnd,x,y,width,scale);
    }
    static void Launch() {
        Process.Start("explorer.exe",@"shell:AppsFolder\"+family+"!App");
    }
    // Exercise real Windows move notifications without touching a user window.
    static void WaitForTest(Func<bool> done) {
        var timer=Stopwatch.StartNew();
        while(!done()) {
            if(timer.ElapsedMilliseconds>2000) throw new Exception("Window callback timeout");
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background,new Action(delegate {}));
            Thread.Sleep(1);
        }
    }
    static void Recheck(Monitor view,IntPtr host,Func<int,int,bool?> hit) {
        WaitForTest(()=>!view.probing);
        view.testCaption=hit;
        view.nextProbe=DateTime.MinValue;
        view.Sync(host,host);
        WaitForTest(()=>!view.probing);
        view.nextProbe=DateTime.MaxValue;
        view.Sync(host,host);
    }
    static void TestStableMove(Monitor one,IntPtr a,Monitor two,IntPtr b) {
        int toggles=0;
        foreach(Window w in new Window[]{one,one.badge,two,two.badge})
            w.IsVisibleChanged+=delegate { toggles++; };
        var mask=Glass.Surface(one.frame).OpacityMask;
        int stationaryX=two.lastX,stationaryY=two.lastY;
        var original=one.span;
        // A failed hit halfway through the scan cannot truncate the usable span.
        Recheck(one,a,(x,y)=>x<200?(bool?)true:null);
        if(one.span!=original || one.misses!=1) throw new Exception("Lost span on failed hit");
        Recheck(one,a,(x,y)=>true);
        if(one.misses!=0) throw new Exception("Probe recovery");

        // Hold a scan open while moving. Its now obsolete 'no space' result
        // must not hide the bar, even if a second window also misses a sample.
        using(var gate=new ManualResetEvent(false)) {
            one.testCaption=delegate(int x,int y) { if(!gate.WaitOne(5000)) return null; return false; };
            one.nextProbe=DateTime.MinValue;
            one.Sync(a,a);
            try {
                for(int i=0;i<24;i++) {
                    int previous=one.lastX;
                    SetWindowPos(a,IntPtr.Zero,-11200+i*13,-11300+i*7,0,0,0x15);
                    WaitForTest(()=>one.lastX!=previous);
                    if(i==4) Recheck(two,b,(x,y)=>null);
                    if(i==8) Recheck(two,b,(x,y)=>true);
                    one.Sync(a,a); two.Sync(b,a);
                    RectI pos;
                    if(!GetWindowRect(one.badge.Handle,out pos) ||
                       pos.L!=one.lastX+one.lastWidth-(int)Math.Round((RestBadge.EdgeGap+RestBadge.BadgeWidth)*one.probeScale) ||
                       two.lastX!=stationaryX || two.lastY!=stationaryY ||
                       GetWindow(a,3)!=one.hwnd || GetWindow(one.hwnd,3)!=one.badge.Handle ||
                       GetWindow(b,3)!=two.hwnd || GetWindow(two.hwnd,3)!=two.badge.Handle)
                        throw new Exception("Overlay jumped while dragging");
                }
            } finally { gate.Set(); }
            WaitForTest(()=>!one.probing);
            one.testCaption=(x,y)=>true;
            one.nextProbe=DateTime.MaxValue;
        }
        one.Sync(a,a);
        if(toggles!=0 || one.span!=original || mask!=Glass.Surface(one.frame).OpacityMask)
            throw new Exception("Unexpected visibility or layout change during movement");
        Recheck(one,a,(x,y)=>null);
        Recheck(one,a,(x,y)=>null);
        if(toggles!=0) throw new Exception("Flicker on transient timeout");
        Recheck(one,a,(x,y)=>null);
        if(one.IsVisible || one.badge.IsVisible) throw new Exception("Stale title after repeated timeouts");
        Recheck(one,a,(x,y)=>true);
        Recheck(one,a,(x,y)=>false);
        if(one.IsVisible || one.badge.IsVisible) throw new Exception("Obstructed title not hidden");
        Recheck(one,a,(x,y)=>true);
        if(!one.IsVisible || !one.badge.IsVisible) throw new Exception("Title not restored");
    }
    static void TestHeaderBounds() {
        // Maximized, 1920 pixels at 125% DPI. A page container and clipped text
        // must not leave only the area beside the window buttons.
        var header=new HeaderControls(new Rect(0,2,1920,40));
        header.Collect(ControlType.MenuBar,new Rect(127,7,271,31),true,false);
        header.Collect(ControlType.Pane,new Rect(1749,0,172,45),false,false);
        if(!header.Collect(ControlType.Group,new Rect(0,0,1440,1030),true,false))
            throw new Exception("Did not inspect header children");
        header.Collect(ControlType.Text,new Rect(400,41,1040,24),true,false);
        header.Collect(ControlType.Button,new Rect(400,-36,1040,40),true,false);
        header.Collect(ControlType.Button,new Rect(400,4,1040,34),true,true);
        var area=header.Available(1.25);
        if(area.Left!=400 || area.Right!=1740) throw new Exception("Unexpected collapsed title");
        var bar=Pill();
        new Toolbar().Layout(bar,area.Width/1.25,1.25,"01/06 09:50",true);
        var metrics=(Grid)bar.FindName("Metrics");
        foreach(int index in new[]{1,4,6,7})
            if(metrics.ColumnDefinitions[index].Width.Value==0) throw new Exception("Missing metric after expansion");
        header.Collect(ControlType.Edit,new Rect(1240,10,450,60),true,false);
        if(header.Available(1.25).Right>=1240) throw new Exception("Search edit covered");
    }
    static void TestScroll(Monitor view,IntPtr host) {
        int width=view.probeWidth;
        double scale=view.probeScale;
        var controls=new List<Rect> {
            new Rect(0,0,240*scale,32*scale),new Rect(width-140*scale,0,140*scale,32*scale)
        };
        view.testHeader=()=>HeaderControls.BetweenControls(0,width,scale,controls);
        Recheck(view,host,(x,y)=>x>240*scale && x<width-220*scale);
        int origin=view.lastX,length=view.lastWidth;
        RectI timer;
        if(!GetWindowRect(view.badge.Handle,out timer)) throw new Exception("No countdown window");
        for(int i=0;i<8;i++) {
            // Replay short no-drag regions alternating between opposite ends.
            int gap=i%2==0 ? (int)(330*scale) : width-(int)(220*scale);
            Recheck(view,host,(x,y)=>x>240*scale && x<width-140*scale && (x<gap || x>gap+48*scale));
            RectI after;
            if(view.lastX!=origin || view.lastWidth!=length || !GetWindowRect(view.badge.Handle,out after) ||
               after.L!=timer.L || after.T!=timer.T) throw new Exception("Scroll moved title or countdown");
        }
        controls.Add(new Rect(width-420*scale,0,280*scale,32*scale));
        Recheck(view,host,(x,y)=>x>240*scale && x<width-420*scale);
        if(view.span.Right>=width-420*scale || view.lastWidth>=length) throw new Exception("Search covered after scrolling");
        view.testHeader=()=>Rect.Empty;
        var narrowed=view.span;
        Recheck(view,host,(x,y)=>true);
        if(view.span!=narrowed) throw new Exception("Shifted on a single unverified scan");
        Recheck(view,host,(x,y)=>true);
        if(view.span.Width<=narrowed.Width) throw new Exception("Stable layout not restored");

        // A stale hit-test result may outlive the accessibility tree rebuild.
        Func<int,int,bool?> narrow=(x,y)=>x>=width-380*scale && x<width-140*scale;
        Recheck(view,host,narrow);
        Recheck(view,host,narrow);
        if(view.span.Width>=326*scale) throw new Exception("Narrow fallback was not exercised");
        controls.RemoveAt(controls.Count-1);
        view.testHeader=()=>HeaderControls.BetweenControls(0,width,scale,controls);
        Recheck(view,host,narrow);
        if(view.lastWidth!=length || view.lastX!=origin)
            throw new Exception("Toolbar stayed collapsed after the header recovered");
        controls.Add(new Rect(width-420*scale,0,280*scale,32*scale));
        Recheck(view,host,narrow);
        if(view.span.Right>=width-420*scale) throw new Exception("Search not respected");
        controls.RemoveAt(controls.Count-1);
        view.nextHeaderCheck=DateTime.MinValue;
        Recheck(view,host,(x,y)=>x>240*scale && x<width-420*scale);
        if(view.lastWidth!=length) throw new Exception("Search closure not detected");
    }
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
        var one=new Monitor(clock) {Opacity=0,testCaption=(dx,dy)=>true,testHeader=()=>Rect.Empty};
        var two=new Monitor(clock) {Opacity=0,testCaption=(dx,dy)=>true,testHeader=()=>Rect.Empty};
        try {
            var custom=Glass.Custom("#0A87F7");
            Glass.Themes[0].Paint(one.bar,one.frame,null);
            one.badge.Theme(Glass.Themes[0]);
            custom.Paint(two.bar,two.frame,null);
            two.badge.Theme(custom);
            one.Track(a); two.Track(b);
            one.Sync(a,a); two.Sync(b,a);
            WaitForTest(()=>!one.probing && !two.probing);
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
            TestStableMove(one,a,two,b);
            TestScroll(one,a);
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
            File.WriteAllText("motion-test.txt","Pair, timeout, 24 drag steps, scroll and header recovery passed. Move events: "+passed+"/12");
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
                TestHeaderBounds();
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
