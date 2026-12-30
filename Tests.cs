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
            var root=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString()));
            try {
                var dir=root.CreateSubdirectory("sessions");
                var index=Path.Combine(root.FullName,"session_index.jsonl");
                var a=Guid.NewGuid().ToString();
                var b=Guid.NewGuid().ToString();
                Func<string,string,string> row=(id,name)=>"{\"id\":\""+id+"\",\"thread_name\":\""+name+"\"}\n";
                File.WriteAllText(index,row(a,"old")+row(a,"A")+row(b,"B"),utf);
                File.WriteAllText(Path.Combine(dir.FullName,"rollout-test-"+a+".jsonl"),meta+start+count+done,utf);
                File.WriteAllText(Path.Combine(dir.FullName,"rollout-test-"+b+".jsonl"),meta+start+count+done.Replace("1800","3600"),utf);
                var sessions=new Sessions(root.FullName);
                sessions.RefreshIndex();
                if(sessions.ForTitle("A").First!=1.8 || sessions.ForTitle("B").First!=3.6 ||
                   sessions.ForTitle("old").First!=-1 || sessions.ForTitle(null).First!=-1 ||
                   sessions.ForTitle("A").First!=1.8) throw new Exception("Window isolation");
                File.Delete(Path.Combine(dir.FullName,"rollout-test-"+b+".jsonl"));
                if(sessions.ForTitle("B").First!=-1 || sessions.ForTitle("A").First!=1.8)
                    throw new Exception("Missing session isolation");
                File.AppendAllText(index,row(b,"A"),utf);
                sessions.RefreshIndex();
                if(sessions.ForTitle("A").First!=-1) throw new Exception("Ambiguous title");
            } finally { root.Delete(true); }
            var q=new Usage();
            q.Feed(meta); q.Feed(start); q.Feed(count);
            var limit=count.Replace("\"info\":","\"rate_limits\":{\"limit_id\":\"codex\",\"primary\":{\"window_minutes\":10080,\"used_percent\":47.0,\"resets_at\":4102444800}},\"info\":");
            q.Feed(limit.Replace("4102444800","1"));
            if(q.RemainingPercent.HasValue) throw new Exception("Expired quota");
            var recovery=new Usage();
            recovery.Feed(meta); recovery.Feed(limit);
            string refreshed=limit.Replace("10:00:15","10:05:15").Replace("47.0","4.0");
            recovery.Feed(refreshed);
            var when=new DateTime(2026,1,1,10,5,15,DateTimeKind.Utc);
            if(!recovery.HasRecovery(when) || recovery.HasRecovery(when.AddMinutes(10)) ||
                !new Usage().Snapshot(recovery).HasRecovery(when)) throw new Exception("Early quota recovery");
            var changedWindow=new Usage();
            changedWindow.Feed(meta); changedWindow.Feed(limit); changedWindow.Feed(refreshed.Replace("10080","300"));
            if(changedWindow.HasRecovery(when)) throw new Exception("Different quota windows");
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
            var published=XMonitor.Published(2136995950824673692L);
            var post=XMonitor.Parse("Plus reset. Tomorrow another one by 4pm PST.",published,published);
            if(post==null || !post.Deadline || post.Time!=new DateTime(2026,12,28,0,0,0,DateTimeKind.Utc))
                throw new Exception("Pacific date rollover");
            var summer=new DateTime(2026,7,1,12,0,0,DateTimeKind.Utc);
            var at=XMonitor.Parse("Codex reset today at 4:30pm PT",summer,summer);
            if(at==null || at.Deadline || at.Time!=summer.AddMinutes(690) ||
                XMonitor.Parse("No reset tomorrow by 4pm PST",published,published)!=null ||
                XMonitor.Parse("Reset today at 4pm PT",summer,summer.AddDays(1))!=null ||
                XMonitor.Parse("Reset tomorrow",summer,summer)!=null ||
                ResetNotice.Resolve(null,post,published)!=post ||
                ResetNotice.Resolve(post,post,post.Time)!=null ||
                ResetNotice.Resolve(notice,post,published)!=post) throw new Exception("X filter or merge");
            string timeline=@"<script id=""__NEXT_DATA__"">{""props"":{""pageProps"":{""timeline"":{""entries"":[{""content"":{""tweet"":{""id_str"":""2136995950824673692"",""user"":{""screen_name"":""thsottiaux""},""full_text"":""Codex reset""}}}]}}}}</script>";
            if(System.Linq.Enumerable.Count(XMonitor.Candidates(timeline,null,published))!=1 ||
                System.Linq.Enumerable.Any(XMonitor.Candidates(timeline,null,published.AddDays(4)))) throw new Exception("X timeline");
            string original="Codex reset tomorrow by 4pm PST";
            string index=@"{""data"":{""scheduled_reset"":{""tweet_id"":""2136995950824673692"",""author"":""thsottiaux"",""tweet_url"":""https://x.com/thsottiaux/status/2136995950824673692"",""text"":""Codex reset tomorrow by 4pm PST""}}}";
            var copies=XMonitor.Copies(index,index.Replace("thsottiaux","other"),index.Replace("scheduled_reset","latest_reset"));
            var reports=copies[2136995950824673692L];
            if(reports.Count!=2 || XMonitor.Consensus(reports,published,published).Time!=post.Time ||
               XMonitor.Consensus(new[]{original},published,published)!=null ||
               XMonitor.Consensus(new[]{original,original.Replace("4pm","5pm")},published,published)!=null ||
               XMonitor.Consensus(new[]{original,original.Replace("by","at")},published,published)!=null ||
               XMonitor.Parse("Reset tomorrow by 4pm PDT",published,published)!=null ||
               !XMonitor.Parse(original.Replace("by","around"),published,published).Label(published).StartsWith("约"))
                throw new Exception("Source agreement");
            var correction=XMonitor.Update("Codex reset tomorrow by 5pm PST",published.AddMinutes(1),published.AddMinutes(2));
            var done=XMonitor.Update("Codex reset completed",published.AddMinutes(3),published.AddMinutes(4));
            if(correction==null || done==null || ResetNotice.Resolve(post,correction,published.AddMinutes(2))!=correction ||
                ResetNotice.Resolve(post,done,published.AddMinutes(4))!=null) throw new Exception("Updated schedule");
            const string feed="<rss><channel><item><title>Codex usage limits</title><pubDate>Sun, 27 Dec 2026 01:21:52 GMT</pubDate><description><![CDATA[<b>Reset tomorrow by 4pm PST</b>]]></description></item></channel></rss>";
            if(OfficialSources.Parse(feed,published).Time!=post.Time ||
                OfficialSources.Parse(feed.Replace("Reset tomorrow by","Service restored at"),published)!=null ||
                OfficialSources.Parse(feed.Replace("Codex","API"),published)!=null ||
                OfficialSources.Parse(feed,published.AddDays(5))!=null) throw new Exception("Official RSS");
            foreach(string account in OfficialSources.Accounts) {
                string embed=@"{""author_url"":""https://x.com/USER"",""url"":""https://x.com/USER/status/2136995950824673692"",""html"":""<p>Codex usage limits reset tomorrow by 4pm PST</p>""}".Replace("USER",account);
                if(XMonitor.FromEmbed(embed,2136995950824673692L,published,account).Time!=post.Time ||
                   XMonitor.FromEmbed(embed,2136995950824673692L,published,"other")!=null ||
                   XMonitor.FromEmbed(embed.Replace("Codex","ChatGPT"),2136995950824673692L,published,account)!=null)
                    throw new Exception("Official profile attribution");
            }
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
            foreach(double dpi in new[]{1.0,1.25,1.5,1.75,2.0,2.5,3.0}) {
                foreach(int pixels in new[]{800,1366,1920,2560,3840}) {
                    double menu=320*dpi,search=pixels-520*dpi;
                    var area=Monitor.FreeSpan(pixels,dpi,(x,y)=>x>=menu && x<search && y<36*dpi);
                    if(area.Width>0 && (area.Left<menu || area.Right>=search || area.Bottom>36*dpi))
                        throw new Exception("Overlapping title controls");
                    if(search-menu>400*dpi && area.Width<350*dpi) throw new Exception("Lost draggable space");
                }
                var split=Monitor.FreeSpan(1500,dpi,(x,y)=>x<300 || x>720);
                if(split.Left<=720 || Monitor.FreeSpan(1500,dpi,(x,y)=>false).Width!=0)
                    throw new Exception("Search exclusion");
                foreach(int room in new[]{112,160,199,200,245,300,326,450,900}) {
                    config.Layout(bar,room,dpi,"明日 08:00",true);
                    double center=room/2.0+((System.Windows.Media.TranslateTransform)bar.RenderTransform).X;
                    if(bar.Visibility==System.Windows.Visibility.Visible &&
                        (center-bar.Width/2<0 || center+bar.Width/2>room-104))
                        throw new Exception("Countdown collision");
                }
            }
            config.Official="";
            foreach(int room in new[]{400,672,1072}) {
                double initial=-1;
                foreach(string labelText in new[]{"01/06 09:50","待更新","09:50","明日 09:50","01/06 09:50"}) {
                    config.Layout(bar,room,1.25,labelText,true);
                    bar.Measure(new System.Windows.Size(room,32));
                    bar.Arrange(new System.Windows.Rect(0,0,bar.Width,28));
                    bar.UpdateLayout();
                    double x=(room-bar.Width)/2+((System.Windows.Media.TranslateTransform)bar.RenderTransform).X;
                    if(initial<0) initial=x;
                    if(x!=initial || ((System.Windows.Controls.TextBlock)bar.FindName("Personal")).Text!=labelText)
                        throw new Exception("Reset label moved the metrics");
                }
            }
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
