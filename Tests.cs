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
            var reader=new Reader();
            File.WriteAllText(path,meta+start+count.Substring(0,10),utf);
            reader.Read(path);
            if(!reader.Data.Running || reader.Data.Output!=0) throw new Exception("Partial record");
            File.AppendAllText(path,count.Substring(10)+count+done,utf);
            reader.Read(path); reader.Read(path);
            if(reader.Data.Speed!=68.5 || reader.Data.First!=1.8 || reader.Data.Running) throw new Exception("Wrong metrics");
            File.AppendAllText(path,start+count,utf);
            reader.Read(path);
            if(reader.Data.Output!=0 || reader.Data.First!=1.8) throw new Exception("TTFT not retained");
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
