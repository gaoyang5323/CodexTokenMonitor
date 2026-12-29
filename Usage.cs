using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Web.Script.Serialization;
using Map = System.Collections.Generic.Dictionary<string,object>;

class Usage {
    public DateTime Start, Updated;
    public long Output;
    public double Seconds, First = -1;
    public bool Running, Desktop;
    long previous = -1;
    string turn;
    static object Get(object o,string key) {
        var map=o as Map;
        object value;
        return map!=null && map.TryGetValue(key,out value) ? value : null;
    }
    static long Number(object o,string key) {
        long n;
        return long.TryParse(Convert.ToString(Get(o,key)),out n) ? n : -1;
    }
    static readonly DateTime Epoch=new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc);
    string quota="额度待测";
    double lastSpeed;
    DateTime speedAt,firstAt,quotaAt;
    double remaining;
    long windowMinutes;
    string plan;
    DateTime recovered;
    public bool HasRecovery(DateTime now) {
        return recovered!=default(DateTime) && now>=recovered && now-recovered<TimeSpan.FromMinutes(10) && ResetUtc>now;
    }
    public double? RemainingPercent { get { return expires>0 ? (double?)remaining : null; } }
    public bool HistoricalQuota { get { return expires>0 && expires<=(DateTime.UtcNow-Epoch).TotalSeconds; } }
    long expires;
    public DateTime ResetUtc { get { return expires>0 && expires<=253402300799L ? Epoch.AddSeconds(expires) : DateTime.MinValue; } }
    public string Quota { get { return (HistoricalQuota?"上次":"")+quota; } }
    void ReadLimits(object limits,DateTime stamp) {
        if(Get(limits,"limit_id") as string!="codex") return;
        foreach(var key in new[]{"primary","secondary"}) {
            var window=Get(limits,key);
            long minutes=Number(window,"window_minutes"),reset=Number(window,"resets_at");
            double used;
            if(minutes<=0 || reset<=(stamp-Epoch).TotalSeconds ||
               !double.TryParse(Convert.ToString(Get(window,"used_percent"),CultureInfo.InvariantCulture),
                   NumberStyles.Float,CultureInfo.InvariantCulture,out used) ||
               double.IsNaN(used) || used<0 || used>100) continue;
            string period=minutes==10080?"周":minutes==1440?"日":minutes%60==0?(minutes/60)+"h":minutes+"m";
            if(stamp<quotaAt) return;
            string currentPlan=Get(limits,"plan_type") as string;
            if(minutes!=windowMinutes || plan!=currentPlan || ResetUtc<=stamp) recovered=default(DateTime);
            else if(stamp>quotaAt && stamp-quotaAt<=TimeSpan.FromHours(1) && ResetUtc-stamp>TimeSpan.FromMinutes(5) &&
                    used<=10 && (100-used)-remaining>=30) recovered=stamp;
            windowMinutes=minutes; plan=currentPlan;
            quotaAt=stamp;
            remaining=100-used;
            quota=period+"额度剩余 "+(100-used).ToString("0.#",CultureInfo.InvariantCulture)+"%";
            expires=reset;
            break;
        }
    }
    public double Speed { get { return Seconds>0 && Output>0 ? Output/Seconds : lastSpeed; } }
    void RecordSpeed(DateTime stamp) {
        if(Seconds>0 && Output>0) { lastSpeed=Output/Seconds; speedAt=stamp; }
    }
    // Build a detached display snapshot without changing any session's counters.
    public Usage Snapshot(Usage history) {
        var result=(Usage)MemberwiseClone();
        if(speedAt<Start && history.speedAt>speedAt) {
            result.lastSpeed=history.Speed; result.speedAt=history.speedAt;
        }
        if(firstAt<Start && history.firstAt>firstAt) {
            result.First=history.First; result.firstAt=history.firstAt;
        }
        if(history.quotaAt>quotaAt) {
            result.quotaAt=history.quotaAt; result.remaining=history.remaining;
            result.recovered=history.recovered; result.windowMinutes=history.windowMinutes; result.plan=history.plan;
            result.quota=history.quota; result.expires=history.expires;
        }
        return result;
    }
    public void Feed(string line) {
        if(line.Length>131072 || !(line.Contains("\"session_meta\"") || line.Contains("\"token_count\"") ||
            line.Contains("\"task_started\"") || line.Contains("\"task_complete\"") || line.Contains("\"turn_aborted\""))) return;
        object root;
        try { root=new JavaScriptSerializer().DeserializeObject(line); }
        catch(ArgumentException) { return; }
        catch(InvalidOperationException) { return; }
        object p=Get(root,"payload");
        if((string)Get(root,"type")=="session_meta") {
            Desktop=Get(p,"source") is string && (string)Get(p,"originator")=="Codex Desktop" &&
                (Get(p,"thread_source")==null || Get(p,"thread_source") as string=="user");
            return;
        }
        DateTime stamp;
        if(!Desktop || Get(root,"type") as string!="event_msg" ||
            !DateTime.TryParse(Get(root,"timestamp") as string,CultureInfo.InvariantCulture,DateTimeStyles.AdjustToUniversal,out stamp)) return;
        var id=Get(p,"turn_id") as string;
        switch(Get(p,"type") as string) {
            case "task_started":
                if(id!=null && turn==id) return;
                // Keep this session's last measured TTFT until a new measurement arrives.
                turn=id; Start=Updated=stamp; Seconds=Output=0; Running=true;
                break;
            case "token_count":
                ReadLimits(Get(p,"rate_limits"),stamp);
                var info=Get(p,"info");
                long total=Number(Get(info,"total_token_usage"),"output_tokens");
                long last=Number(Get(info,"last_token_usage"),"output_tokens");
                if(total<0 || last<0 || total==previous) return;
                long add=previous>=0 && total>previous ? total-previous : last;
                previous=total;
                if(!Running) return;
                Output+=add; Updated=stamp; Seconds=(stamp-Start).TotalSeconds;
                RecordSpeed(stamp);
                break;
            case "turn_aborted":
            case "task_complete":
                if(!Running || (turn!=null && id!=null && id!=turn)) return;
                Running=false; Updated=stamp;
                long ms=Number(p,"duration_ms");
                Seconds=ms>0 ? ms/1000.0 : (stamp-Start).TotalSeconds;
                long firstMs=Number(p,"time_to_first_token_ms");
                if(firstMs>=0) { First=firstMs/1000.0; firstAt=stamp; }
                RecordSpeed(stamp);
                break;
        }
    }
}

// Keep only numeric samples and the byte offset of the last complete record.
class Reader {
    long offset;
    long observed=-1;
    public Usage Data=new Usage();
    public void Read(string path) {
        long size=new FileInfo(path).Length;
        if(size==observed) return;
        using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)) {
            if(file.Length<offset) { offset=0; Data=new Usage(); }
            if(offset>0 && !Data.Desktop) { observed=size; return; }
            if(file.Length==offset) return;
            file.Position=offset;
            var block=new byte[65536];
            var record=new MemoryStream();
            int n;
            while((n=file.Read(block,0,block.Length))>0) {
                int start=0;
                for(int i=0;i<n;i++) {
                    if(block[i]!=10) continue;
                    if(record.Length<=131072) {
                        record.Write(block,start,i-start);
                        Data.Feed(System.Text.Encoding.UTF8.GetString(record.GetBuffer(),0,(int)record.Length));
                    }
                    if(offset==0 && !Data.Desktop) { offset=file.Length; observed=size; return; }
                    offset=file.Position-n+i+1;
                    start=i+1; record.SetLength(0);
                }
                if(record.Length<=131072) record.Write(block,start,n-start);
            }
            observed=size;
        }
    }
}
class Sessions {
    readonly Dictionary<string,Reader> readers=new Dictionary<string,Reader>();
    readonly string home;
    public Sessions(string root=null) {
        home=root ?? Environment.GetEnvironmentVariable("CODEX_HOME") ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
    }
    Dictionary<string,string> titles=new Dictionary<string,string>();
    readonly Dictionary<string,string> files=new Dictionary<string,string>();
    long indexLength=-1;
    DateTime indexTime,scanAfter;

    public void RefreshIndex() {
        var index=new FileInfo(Path.Combine(home,"session_index.jsonl"));
        if(!index.Exists) { titles.Clear(); indexLength=-1; return; }
        if(indexLength==index.Length && indexTime==index.LastWriteTimeUtc) return;
        var names=new Dictionary<Guid,string>();
        var json=new JavaScriptSerializer();
        using(var file=index.Open(FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
        using(var input=new StreamReader(file)) {
            string line;
            while((line=input.ReadLine())!=null) {
                Map row;
                try { row=json.Deserialize<Map>(line); }
                catch(ArgumentException) { continue; }
                catch(InvalidOperationException) { continue; }
                object id,name;
                Guid key;
                if(row!=null && row.TryGetValue("id",out id) && Guid.TryParse(id as string,out key)
                    && row.TryGetValue("thread_name",out name)) names[key]=name as string;
            }
        }
        // Renames append another entry for the same id. Never guess among duplicate titles.
        titles=names.Where(p=>!String.IsNullOrWhiteSpace(p.Value)).GroupBy(p=>p.Value)
            .Where(g=>g.Count()==1).ToDictionary(g=>g.Key,g=>g.First().Key.ToString());
        indexLength=index.Length; indexTime=index.LastWriteTimeUtc;
        scanAfter=default(DateTime);
    }
    public Usage ForTitle(string title) {
        string id,path;
        if(String.IsNullOrEmpty(title) || !titles.TryGetValue(title,out id)) return new Usage();
        if(!files.TryGetValue(id,out path) || !File.Exists(path)) {
            if(DateTime.UtcNow<scanAfter) return new Usage();
            scanAfter=DateTime.UtcNow.AddSeconds(5);
            files.Clear();
            foreach(string f in Directory.EnumerateFiles(Path.Combine(home,"sessions"),"rollout-*.jsonl",SearchOption.AllDirectories)) {
                string stem=Path.GetFileNameWithoutExtension(f);
                Guid key;
                if(stem.Length>=36 && Guid.TryParseExact(stem.Substring(stem.Length-36),"D",out key))
                    files[key.ToString()]=f;
            }
            if(!files.TryGetValue(id,out path)) return new Usage();
        }
        Reader reader;
        if(!readers.TryGetValue(path,out reader)) {
            if(readers.Count>=80) readers.Clear();
            readers[path]=reader=new Reader();
        }
        reader.Read(path);
        return reader.Data.Snapshot(new Usage());
    }
    string[] paths=new string[0];
    DateTime next;
    // Background token events must not take focus from a newer request.
    internal static Usage SelectTurn(Usage current, Usage candidate) {
        return candidate.Start>current.Start ? candidate : current;
    }
    Usage lastDisplay=new Usage();
    public Usage Latest() {
        if(DateTime.UtcNow>=next) {
            var dir=new DirectoryInfo(Path.Combine(home,"sessions"));
            if(!dir.Exists) return lastDisplay;
            paths=dir.EnumerateFiles("rollout-*.jsonl",SearchOption.AllDirectories)
                .OrderByDescending(f=>f.LastWriteTimeUtc).Take(80).Select(f=>f.FullName).ToArray();
            foreach(string key in readers.Keys.Except(paths).ToArray()) readers.Remove(key);
            next=DateTime.UtcNow.AddSeconds(5);
        }
        Usage best=new Usage();
        foreach(string path in paths) {
            // Windows can report stale write times while Codex keeps the log open.
            Reader r;
            if(!readers.TryGetValue(path,out r)) readers[path]=r=new Reader();
            try { r.Read(path); } catch(IOException) { continue; } catch(UnauthorizedAccessException) { continue; }
            best=SelectTurn(best,r.Data);
        }
        var snapshot=best.Snapshot(lastDisplay);
        foreach(var reader in readers.Values) snapshot=snapshot.Snapshot(reader.Data);
        lastDisplay=snapshot;
        return snapshot;
    }
}
