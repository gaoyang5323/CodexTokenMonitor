using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Forms=System.Windows.Forms;
using Drawing=System.Drawing;

sealed class Toolbar {
    [Flags] internal enum Items { Rate=1, Delay=2, Quota=4, Countdown=8, Motto=16, Personal=32, Official=64, All=127 }
    internal Items Selected=Items.All & ~Items.Official;
    public string Personal="", Official="";
    public bool ShowNotice { get { return Has(Items.Official); } }
    internal string Motto="";
    internal int Position=50, MottoPosition=75;
    internal bool Follow=true;
    string file;
    public bool Countdown { get { return Has(Items.Countdown); } }
    bool Has(Items flag) { return (Selected & flag)!=0; }

    public static Toolbar Load(string path) {
        var result=new Toolbar { file=path };
        try {
            var lines=File.ReadAllLines(path);
            int flags;
            if((lines.Length==5 || lines.Length==6) && int.TryParse(lines[0],out flags) && flags>=0 && flags<=(int)Items.All) {
                result.Selected=(Items)flags;
                if(lines.Length==5) result.Selected|=Items.Personal;
                result.Motto=lines[1].Trim();
                int n;
                if(int.TryParse(lines[2],out n) && n>=0 && n<=100) result.Position=n;
                if(int.TryParse(lines[3],out n) && n>=0 && n<=100) result.MottoPosition=n;
                result.Follow=lines[4]!="0";
            }
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
        return result;
    }
    internal void Save() {
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.WriteAllLines(file,new[]{((int)Selected).ToString(),Motto,Position.ToString(),MottoPosition.ToString(),Follow?"1":"0","v2"});
    }

    static Forms.TrackBar Slider(Forms.Form dialog,int y,int value) {
        var slider=new Forms.TrackBar { Left=12, Top=y, Width=224, Maximum=100, TickFrequency=10,
            Value=value, BackColor=Drawing.Color.White };
        dialog.Controls.Add(slider);
        for(int i=0;i<3;i++) {
            int target=i*50;
            var button=new Forms.Button { Left=240+51*i,Top=y,Width=48,Height=30,
                Text=new[]{"左","中","右"}[i], FlatStyle=Forms.FlatStyle.System };
            button.Click+=delegate { slider.Value=target; };
            slider.EnabledChanged+=delegate { button.Enabled=slider.Enabled; };
            dialog.Controls.Add(button);
        }
        return slider;
    }

    public void Edit(Action refresh) {
        using(var dialog=new Forms.Form {
            Text="顶栏内容", StartPosition=Forms.FormStartPosition.CenterScreen,
            FormBorderStyle=Forms.FormBorderStyle.FixedDialog, MaximizeBox=false, MinimizeBox=false,
            AutoScaleMode=Forms.AutoScaleMode.Dpi, AutoScaleDimensions=new Drawing.SizeF(96,96),
            Font=new Drawing.Font("Microsoft YaHei UI",10),
            ClientSize=new Drawing.Size(410,452), BackColor=Drawing.Color.White
        }) {
            dialog.SuspendLayout();
            var names=new[]{"输出速率","首字等待 (TTFT)","剩余额度","休息倒计时","个人格言","个人恢复时间","官方预告（联网）"};
            var checks=new Forms.CheckBox[names.Length];
            for(int i=0;i<names.Length;i++) {
                checks[i]=new Forms.CheckBox { Text=names[i], AutoSize=true, Left=20+i%2*180,
                    Top=18+i/2*36, Checked=Has((Items)(1<<i)) };
                dialog.Controls.Add(checks[i]);
            }
            var input=new Forms.TextBox { Left=20, Top=161, Width=370, Text=Motto };
            input.TextChanged+=delegate { if(input.Text.Trim().Length>0) checks[4].Checked=true; };
            var note=new Forms.Label { Left=20, Top=197, AutoSize=true, ForeColor=Drawing.Color.DimGray,
                Text="格言留空时隐藏。隐藏倒计时后，到点仍会提醒。" };
            var cancel=new Forms.Button { Left=208, Top=399, Width=86, Height=34,
                Text="取消", DialogResult=Forms.DialogResult.Cancel };
            var ok=new Forms.Button { Left=304, Top=399, Width=86, Height=34,
                Text="保存", DialogResult=Forms.DialogResult.OK };
            dialog.Controls.AddRange(new Forms.Control[]{input,note,cancel,ok});
            dialog.AcceptButton=ok;
            dialog.CancelButton=cancel;
            dialog.Controls.Add(new Forms.Label { Text="指标位置",Left=20,Top=233,AutoSize=true });
            var position=Slider(dialog,258,Position);
            var follow=new Forms.CheckBox { Text="格言跟随指标",Left=20,Top=307,AutoSize=true,Checked=Follow };
            dialog.Controls.Add(follow);
            var offset=Slider(dialog,335,MottoPosition);
            offset.Enabled=!Follow;
            var previous=(Toolbar)MemberwiseClone();
            EventHandler preview=delegate {
                Selected=0;
                for(int i=0;i<checks.Length;i++) if(checks[i].Checked) Selected|=(Items)(1<<i);
                Motto=input.Text.Replace('\r',' ').Replace('\n',' ').Trim();
                Position=position.Value;
                MottoPosition=offset.Value;
                Follow=follow.Checked;
                offset.Enabled=!Follow;
                refresh();
            };
            foreach(var check in checks) check.CheckedChanged+=preview;
            input.TextChanged+=preview;
            position.ValueChanged+=preview;
            offset.ValueChanged+=preview;
            follow.CheckedChanged+=preview;
            dialog.ResumeLayout(true);
            if(dialog.ShowDialog()!=Forms.DialogResult.OK) {
                Selected=previous.Selected; Motto=previous.Motto; Position=previous.Position;
                MottoPosition=previous.MottoPosition; Follow=previous.Follow;
                refresh();
                return;
            }
            try { Save(); }
            catch(IOException) { SaveWarning(); }
            catch(UnauthorizedAccessException) { SaveWarning(); }
        }
    }
    static void SaveWarning() { Forms.MessageBox.Show("顶栏已更新，但无法保存到当前用户目录。"); }

    static double Place(double width,int percent,double size,double left,double right) {
        double middle=Math.Max(left,Math.Min(right-size,(width-size)/2));
        return percent<=50 ? left+(middle-left)*percent/50
                           : middle+(right-size-middle)*(percent-50)/50;
    }

    static double TimeWidth(Border bar,string name,string value,double used,double available,bool joined=false) {
        if(String.IsNullOrEmpty(value)) return 0;
        var text=(TextBlock)bar.FindName(name);
        // Reserve the full date so a short reset label cannot recenter every metric.
        if(name=="Personal" && text.MinWidth==0) {
            text.Text="00/00 00:00";
            text.Measure(new Size(double.PositiveInfinity,28));
            text.MinWidth=Math.Ceiling(text.DesiredSize.Width);
        }
        text.Text=value;
        var group=(StackPanel)bar.FindName(name+"Group");
        ((Border)bar.FindName(name+"Separator")).Visibility=used>0 && !joined?Visibility.Visible:Visibility.Collapsed;
        group.Visibility=Visibility.Visible;
        group.Measure(new Size(double.PositiveInfinity,28));
        double size=Math.Ceiling(group.DesiredSize.Width)+3;
        return used+size<=available ? size : 0;
    }

    public void Layout(Border bar,double width,double scale=1,string personal=null,bool bounded=false) {
        var grid=(Grid)bar.FindName("Metrics");
        var motto=(TextBlock)bar.FindName("Motto");
        var divider=(Border)bar.FindName("Divider");
        bool rate=Has(Items.Rate),delay=Has(Items.Delay),quota=Has(Items.Quota);
        double left=bounded?16:120,right=width-(bounded?RestBadge.EdgeGap:RestBadge.RightInset)-RestBadge.BadgeWidth-20;
        double available=right-left;
        // Keep the quota ring first, then the throughput and latency when space permits.
        if(available<60) quota=false;
        double room=available-(quota?76:0);
        if(room<(rate?110:76)) delay=false;
        if(room<86) rate=false;
        ((TextBlock)bar.FindName("Unit")).Visibility=delay?Visibility.Collapsed:Visibility.Visible;
        ((TextBlock)bar.FindName("Caption")).Text=rate?"·":"TTFT";
        double[] columns={rate?16:0,rate?(delay?45:70):0,0,delay?(rate?9:36):0,delay?40:0,
            quota && (rate || delay)?16:0,quota?60:0,0,0};
        double baseWidth=System.Linq.Enumerable.Sum(columns);
        ((UIElement)bar.FindName("PersonalIcon")).Visibility=quota?Visibility.Collapsed:Visibility.Visible;
        ((UIElement)bar.FindName("PersonalDot")).Visibility=quota?Visibility.Visible:Visibility.Collapsed;
        if(Has(Items.Personal)) columns[7]=TimeWidth(bar,"Personal",personal??Personal,baseWidth,available,quota);
        if(ShowNotice) columns[8]=TimeWidth(bar,"Official",Official,baseWidth+columns[7],available);
        double metrics=0;
        for(int i=0;i<columns.Length;i++) {
            grid.ColumnDefinitions[i].Width=new GridLength(columns[i]);
            metrics+=columns[i];
        }
        foreach(UIElement child in grid.Children)
            child.Visibility=columns[Grid.GetColumn(child)]>0?Visibility.Visible:Visibility.Collapsed;
        grid.Width=metrics;
        grid.Visibility=metrics>0?Visibility.Visible:Visibility.Collapsed;

        // Reserve the host controls and the reminder even before it becomes due.
        double gap=metrics>0?18:0;
        double size=0;
        motto.Text=Motto;
        if(Has(Items.Motto) && Motto.Length>0 && right-left-metrics-gap>=48) {
            motto.Width=double.NaN;
            motto.Margin=new Thickness(0);
            motto.Visibility=Visibility.Visible;
            motto.Measure(new Size(double.PositiveInfinity,28));
            size=Math.Min(Math.Min(300,right-left-metrics-gap),Math.Ceiling(motto.DesiredSize.Width)+2);
        }
        if(size==0) gap=0;
        double start=Place(width,Position,metrics+gap+size,left,right);
        double quote=start+metrics+gap;
        if(!Follow && size>0) {
            bool before=metrics>0 && MottoPosition<Position;
            start=Place(width,Position,metrics,left+(before?size+gap:0),right-(before?0:size+gap));
            quote=before?Place(width,MottoPosition,size,left,start-gap)
                        :Place(width,MottoPosition,size,metrics>0?start+metrics+gap:left,right);
        }
        double origin=metrics==0?quote:Math.Min(start,quote);
        double end=metrics==0?quote+size:Math.Max(start+metrics,quote+size);
        bar.Width=end-origin+24;
        bar.Visibility=metrics+size>0?Visibility.Visible:Visibility.Collapsed;
        grid.Margin=new Thickness(11+start-origin,0,0,0);
        motto.Margin=new Thickness(11+quote-origin,0,0,0);
        motto.Width=size;
        motto.Visibility=size>0?Visibility.Visible:Visibility.Collapsed;
        divider.Visibility=Follow && gap>0?Visibility.Visible:Visibility.Collapsed;
        divider.Margin=new Thickness(11+quote-origin-gap/2,0,0,0);
        // Render transforms run after layout rounding. Snap the offset to a physical pixel too.
        double pixels=Math.Round((origin+end-width)*scale/2);
        double limit=Math.Floor((right-width/2-(end-origin)/2)*scale);
        ((TranslateTransform)bar.RenderTransform).X=Math.Min(pixels,limit)/scale;
    }
}
