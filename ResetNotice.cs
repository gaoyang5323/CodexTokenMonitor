using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Web.Script.Serialization;

sealed class ResetNotice {
    sealed class Feed {
        public bool? demoMode { get; set; }
        public string dataSource { get; set; }
        public Notice[] announcements { get; set; }
    }
    sealed class Notice {
        public string providerId { get; set; }
        public string product { get; set; }
        public string status { get; set; }
        public string scheduledFor { get; set; }
        public string scheduleType { get; set; }
    }
    public DateTime Time;
    public bool Deadline;
    public static string Local(DateTime utc,DateTime now) {
        var local=utc.ToLocalTime();
        var today=now.ToLocalTime().Date;
        string pattern=local.Date==today?"HH:mm":local.Date==today.AddDays(1)?"明日 HH:mm":"MM/dd HH:mm";
        return local.ToString(pattern,CultureInfo.InvariantCulture);
    }
    public string Label(DateTime now) {
        return Time>now ? Local(Time,now)+(Deadline?"前":"") : "暂无";
    }
    internal static ResetNotice Parse(string json,DateTime now) {
        var feed=new JavaScriptSerializer().Deserialize<Feed>(json);
        if(feed==null || feed.demoMode!=false || feed.dataSource!="remote-api" || feed.announcements==null) return null;
        var result=new ResetNotice();
        foreach(var entry in feed.announcements) {
            DateTime time;
            if(entry==null || entry.providerId!="chatgpt" || entry.product!="Codex" || entry.status!="scheduled" ||
                !DateTime.TryParse(entry.scheduledFor,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out time) ||
                time<=now || (result.Time>now && time>=result.Time)) continue;
            result.Time=time;
            result.Deadline=entry.scheduleType=="deadline";
        }
        return result;
    }
    static readonly string client=Guid.NewGuid().ToString();
    public static ResetNotice Fetch() {
        try {
            var request=(HttpWebRequest)WebRequest.Create("https://api.resets.page/api/monitor/snapshot");
            request.Headers["X-Client-Id"]=client;
            request.Timeout=request.ReadWriteTimeout=10000;
            request.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
            using(var response=request.GetResponse())
            using(var reader=new StreamReader(response.GetResponseStream())) {
                char[] buffer=new char[2097153];
                int count=reader.ReadBlock(buffer,0,buffer.Length);
                if(count<buffer.Length) return Parse(new string(buffer,0,count),DateTime.UtcNow);
            }
        } catch(WebException) {} catch(IOException) {} catch(ArgumentException) {} catch(InvalidOperationException) {}
        return null;
    }
}
