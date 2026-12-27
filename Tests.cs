using System;
using System.IO;
using System.Text;

static class UsageTests {
    public static void Run() {
        string path=Path.GetTempFileName();
        var utf=new UTF8Encoding(false);
        try {
            string meta="{\"type\":\"session_meta\",\"payload\":{\"originator\":\"Codex Desktop\",\"source\":\"vscode\",\"thread_source\":\"user\"}}\n";
            string start="{\"timestamp\":\"2026-01-01T10:00:00Z\",\"type\":\"event_msg\",\"payload\":{\"type\":\"task_started\"}}\n";
            string count="{\"timestamp\":\"2026-01-01T10:00:15Z\",\"type\":\"event_msg\",\"payload\":{\"type\":\"token_count\",\"info\":{\"total_token_usage\":{\"output_tokens\":5070},\"last_token_usage\":{\"output_tokens\":1370}}}}\n";
            string done="{\"timestamp\":\"2026-01-01T10:00:20Z\",\"type\":\"event_msg\",\"payload\":{\"type\":\"task_complete\",\"duration_ms\":20000,\"time_to_first_token_ms\":1800}}\n";
            var q=new Usage();
            q.Feed(meta); q.Feed(start); q.Feed(count);
            var limit=count.Replace("\"info\":","\"rate_limits\":{\"limit_id\":\"codex\",\"primary\":{\"window_minutes\":10080,\"used_percent\":47.0,\"resets_at\":4102444800}},\"info\":");
            q.Feed(limit.Replace("4102444800","1"));
            if(q.RemainingPercent.HasValue) throw new Exception("Expired quota");
            q.Feed(limit);
            if(q.Quota!="周额度剩余 53%" || q.Output!=1370) throw new Exception("Quota-only update");
            q.Feed(limit.Replace("47.0","100.0"));
            if(q.Quota!="周额度剩余 0%") throw new Exception("Exhausted quota");
            q.Feed(done);
            var fresh=new Usage();
            fresh.Feed(meta); fresh.Feed(start.Replace("10:00:00","10:01:00"));
            var held=fresh.Snapshot(q);
            if(held.Speed!=68.5 || held.First!=1.8 || held.ResetUtc.Year!=2100 || held.RemainingPercent!=0 || fresh.Output!=0)
                throw new Exception("New chat fallback");
            fresh.Feed(count.Replace("10:00:15","10:01:10"));
            var partial=fresh.Snapshot(held);
            if(partial.Speed!=137 || partial.First!=1.8 || partial.RemainingPercent!=0)
                throw new Exception("Independent refresh");
            var old=new Usage();
            old.Feed(meta); old.Feed(limit.Replace("4102444800","1767355200"));
            if(old.RemainingPercent!=53 || !old.HistoricalQuota) throw new Exception("Historical quota");
            var reader=new Reader();
            File.WriteAllText(path,meta+start+count.Substring(0,10),utf);
            reader.Read(path);
            if(!reader.Data.Running || reader.Data.Output!=0) throw new Exception("Partial record");
            File.AppendAllText(path,count.Substring(10)+count+done,utf);
            reader.Read(path); reader.Read(path);
            if(reader.Data.Speed!=68.5 || reader.Data.First!=1.8 || reader.Data.Running) throw new Exception("Wrong metrics");
            File.AppendAllText(path,start+count,utf);
            reader.Read(path);
            if(reader.Data.Output!=0 || reader.Data.Speed!=68.5 || reader.Data.First!=1.8) throw new Exception("TTFT not retained");
            var other=new Usage();
            other.Feed(meta); other.Feed(start);
            if(other.First>=0) throw new Exception("Cross-session TTFT");
            other.Feed(start.Replace("10:00:00","09:59:00"));
            other.Feed(count);
            if(Sessions.SelectTurn(other,reader.Data).First!=1.8 ||
               Sessions.SelectTurn(reader.Data,other).First!=1.8)
                throw new Exception("Background output displaced newer request");
            File.AppendAllText(path,done.Replace("1800","3642"),utf);
            reader.Read(path);
            if(reader.Data.First!=3.642) throw new Exception("TTFT not refreshed");
            File.AppendAllText(path,start+done.Replace("time_to_first_token_ms","missing")+start+
                done.Replace("task_complete","turn_aborted").Replace("time_to_first_token_ms","missing"),utf);
            reader.Read(path);
            if(reader.Data.First!=3.642) throw new Exception("Lost TTFT after missing sample");
            File.WriteAllText(path,meta.Replace("user","guardian_review")+start+count,utf);
            reader.Read(path);
            if(reader.Data.Desktop || reader.Data.Output!=0) throw new Exception("Background task");
        } finally { File.Delete(path); }
    }
}

static class ToolbarTests {
    public static void Run(System.Windows.Controls.Border bar) {
        string file=Path.GetTempFileName();
        try {
            var config=Toolbar.Load(file);
            string json=@"{""demoMode"":false,""dataSource"":""remote-api"",""announcements"":[
                {""providerId"":""chatgpt"",""product"":""Codex"",""status"":""scheduled"",""scheduleType"":""deadline"",""scheduledFor"":""2030-01-01T12:00:00Z""}]}";
            var now=new DateTime(2030,1,1,11,0,0,DateTimeKind.Utc);
            var notice=ResetNotice.Parse(json,now);
            if(notice.Time!=now.AddHours(1) || !notice.Label(now).EndsWith("前") ||
                notice.Label(now.AddHours(1))!="暂无" || ResetNotice.Parse(json.Replace("false","true"),now)!=null ||
                ResetNotice.Parse(json.Replace("Codex","Claude"),now).Time!=DateTime.MinValue) throw new Exception("Reset notice");
            var chip=new System.Windows.Controls.Border();
            var label=new System.Windows.Controls.TextBlock();
            RestBadge.StyleBadge(chip,label,null,121);
            if(chip.BorderThickness.Left!=0) throw new Exception("Early rest warning");
            RestBadge.StyleBadge(chip,label,null,120);
            if(chip.BorderThickness.Left!=1) throw new Exception("Missing rest warning");
            RestBadge.StyleBadge(chip,label,null,0);
            if(chip.BorderThickness.Left!=2 || label.FontSize!=14) throw new Exception("Missing rest alert");
            if(ResetNotice.Local(now.AddDays(1),now).IndexOf("明日")!=0) throw new Exception("Tomorrow");
            config.Layout(bar,1200);
            if(bar.Width!=210 || !config.Countdown) throw new Exception("Default toolbar");
            config.Selected=Toolbar.Items.All;
            config.Personal="12/27 08:00"; config.Official="12/28 18:00前";
            config.Layout(bar,1200);
            if(bar.Width<380) throw new Exception("Missing reset labels");
            var official=(System.Windows.Controls.TextBlock)bar.FindName("Official");
            var separator=(System.Windows.Controls.Border)bar.FindName("OfficialSeparator");
            if(official.Text!=config.Official || separator.Visibility!=System.Windows.Visibility.Visible)
                throw new Exception("Reset icon label");
            config.Selected=Toolbar.Items.Official;
            config.Layout(bar,1200);
            if(separator.Visibility!=System.Windows.Visibility.Collapsed ||
                ((System.Windows.Controls.StackPanel)bar.FindName("PersonalGroup")).Visibility!=System.Windows.Visibility.Collapsed)
                throw new Exception("Standalone announcement");
            config.Selected=Toolbar.Items.All;
            config.Layout(bar,640);
            if(bar.Width!=210) throw new Exception("Narrow reset labels");
            config.Motto="专注当下"+new string('字',80);
            config.Follow=false; config.Position=80; config.MottoPosition=20;
            config.Selected=Toolbar.Items.Delay|Toolbar.Items.Motto;
            config.Save();
            var saved=Toolbar.Load(file);
            if(saved.Motto!=config.Motto || saved.Selected!=config.Selected || saved.Countdown ||
                saved.Follow || saved.Position!=80 || saved.MottoPosition!=20) throw new Exception("Toolbar preferences");
            var grid=(System.Windows.Controls.Grid)bar.FindName("Metrics");
            var motto=(System.Windows.Controls.TextBlock)bar.FindName("Motto");
            foreach(double scale in new[]{1.0,1.25,1.5,2.0})
            foreach(int width in new[]{640,800,1440})
            foreach(bool follow in new[]{true,false})
            foreach(int position in new[]{0,50,100})
            foreach(int offset in new[]{0,50,100})
            for(int i=0;i<32;i++) {
                config.Selected=(Toolbar.Items)i;
                config.Follow=follow; config.Position=position; config.MottoPosition=offset;
                config.Layout(bar,width,scale);
                double offsetPixels=((System.Windows.Media.TranslateTransform)bar.RenderTransform).X*scale;
                if(Math.Abs(offsetPixels-Math.Round(offsetPixels))>0.0001) throw new Exception("Fractional pixel offset");
                bar.Measure(new System.Windows.Size(width,40));
                bar.Arrange(new System.Windows.Rect(0,0,bar.Width,28));
                double mid=width/2.0+((System.Windows.Media.TranslateTransform)bar.RenderTransform).X;
                if(mid-bar.Width/2<107 || mid+bar.Width/2>width-270) throw new Exception("Unsafe position");
                if((grid.Width>0)!=((i&7)!=0) || (motto.Width>0)!=((i&16)!=0 && (width>=800 || (i&7)!=7)))
                    throw new Exception("Content selection "+i+" at "+width);
                if(grid.Width>0 && motto.Width>0 && grid.Margin.Left+grid.Width>motto.Margin.Left &&
                   motto.Margin.Left+motto.Width>grid.Margin.Left) throw new Exception("Toolbar collision");
            }
        } finally { File.Delete(file); }
    }
}
