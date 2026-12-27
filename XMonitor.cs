using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Map=System.Collections.Generic.Dictionary<string,object>;

static class XMonitor {
    const string Profile="https://x.com/thsottiaux";
    static readonly DateTime Epoch=new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc);
    static object Field(object data,params string[] keys) {
        foreach(string key in keys) {
            var map=data as Map;
            if(map==null || !map.TryGetValue(key,out data)) return null;
        }
        return data;
    }
    static object Json(string data) {
        if(String.IsNullOrEmpty(data)) return null;
        try { return new JavaScriptSerializer().DeserializeObject(data); }
        catch(ArgumentException) {} catch(InvalidOperationException) {} catch(FormatException) {} catch(OverflowException) {}
        return null;
    }
    // Snowflake timestamps supply the publication instant independently of the viewer's timezone.
    internal static DateTime Published(long id) {
        return Epoch.AddMilliseconds((id>>22)+1288834974657L);
    }
    static readonly Regex Clock=new Regex(@"\b(?:(by|before|at|around)\s+)?(1[0-2]|[1-9])(?::([0-5]\d))?\s*([ap])\.?m\.?\s*(?:\(\s*)?(pst|pdt|pt|pacific(?: time)?)\b",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    internal static ResetNotice Parse(string body,DateTime posted,DateTime now) {
        if(String.IsNullOrEmpty(body) || body.Length>12000 || posted>now || posted<now.AddDays(-3)) return null;
        string text=body.ToLowerInvariant();
        if(!Regex.IsMatch(text,@"\bresets?\b") || Regex.IsMatch(text,@"\b(no|not|never|won't|cancel\w*|postpon\w*|yesterday|maybe|might)\b|\?")) return null;
        var times=Clock.Matches(text);
        if(times.Count!=1) return null;
        var days=Regex.Matches(text,@"\b(today|tomorrow|tonight)\b");
        if(days.Count!=1) return null;
        var match=times[0];
        int hour=int.Parse(match.Groups[2].Value)%12+(match.Groups[4].Value=="p"?12:0);
        int minute=match.Groups[3].Success?int.Parse(match.Groups[3].Value):0;
        var zone=TimeZoneInfo.FindSystemTimeZoneById("Pacific Standard Time");
        var day=TimeZoneInfo.ConvertTimeFromUtc(posted,zone).Date;
        if(days[0].Value=="tomorrow") day=day.AddDays(1);
        var target=day.AddHours(hour).AddMinutes(minute);
        if(zone.IsInvalidTime(target) || zone.IsAmbiguousTime(target)) return null;
        var time=TimeZoneInfo.ConvertTimeToUtc(target,zone);
        var offset=zone.GetUtcOffset(target).TotalHours;
        if((match.Groups[5].Value=="pst" && offset!=-8) || (match.Groups[5].Value=="pdt" && offset!=-7)) return null;
        string prefix=match.Groups[1].Value;
        return time>now ? new ResetNotice { Posted=posted, Time=time, Approximate=prefix=="around", Deadline=prefix=="by" || prefix=="before" } : null;
    }
    internal static ResetNotice Update(string text,DateTime posted,DateTime now) {
        var scheduled=Parse(text,posted,now);
        if(scheduled!=null) return scheduled;
        if(text!=null && text.Length<=12000 && posted<=now && posted>=now.AddDays(-3) &&
           !Regex.IsMatch(text,@"(?i)\b(not|never|another|tomorrow|next|maybe)\b|\?") &&
           Regex.IsMatch(text,@"(?i)\b(?:codex|global|plus|limits?)\b.{0,48}\breset\b.{0,32}\b(?:cancelled|canceled|postponed|completed|done)\b"))
            return new ResetNotice { Posted=posted, Withdrawn=true };
        return null;
    }
    internal static ResetNotice FromEmbed(string json,long id,DateTime now,string account="thsottiaux") {
        object post=Json(json);
        string author="https://x.com/"+account;
        if(!String.Equals(Field(post,"author_url") as string,author,StringComparison.OrdinalIgnoreCase) ||
           !String.Equals(Field(post,"url") as string,author+"/status/"+id,StringComparison.OrdinalIgnoreCase)) return null;
        var html=Field(post,"html") as string;
        if(html==null || html.Length>65536) return null;
        var paragraph=Regex.Match(html,@"<p\b[^>]*>(.*?)</p>",RegexOptions.Singleline);
        string text=WebUtility.HtmlDecode(Regex.Replace(paragraph.Groups[1].Value,"<[^>]+>"," "));
        return account=="thsottiaux" ? Update(text,Published(id),now) : OfficialSources.Classify(text,Published(id),now);
    }
    internal static Dictionary<long,List<string>> Copies(params string[] indexes) {
        var copies=new Dictionary<long,List<string>>();
        foreach(string json in indexes) {
            var data=Field(Json(json),"data");
            var seen=new HashSet<long>();
            foreach(string key in new[]{"scheduled_reset","latest_reset"}) {
                var item=Field(data,key);
                string author=Field(item,"source","author") as string ?? Field(item,"author") as string;
                string url=Field(item,"source","url") as string ?? Field(item,"tweet_url") as string;
                string value=Field(item,"id") as string ?? Field(item,"tweet_id") as string;
                string text=Field(item,"text") as string;
                long id;
                if(author!="thsottiaux" || !long.TryParse(value,out id) || url!=Profile+"/status/"+id ||
                    String.IsNullOrEmpty(text) || text.Length>12000 || !Regex.IsMatch(text,@"(?i)\bresets?\b") || !seen.Add(id)) continue;
                if(!copies.ContainsKey(id)) copies[id]=new List<string>();
                copies[id].Add(text);
            }
        }
        return copies;
    }
    internal static ResetNotice Consensus(IEnumerable<string> copies,DateTime posted,DateTime now) {
        ResetNotice first=null;
        int count=0;
        foreach(var copy in copies) {
            var parsed=Update(copy,posted,now);
            if(parsed==null || (first!=null && (first.Time!=parsed.Time || first.Deadline!=parsed.Deadline ||
                first.Approximate!=parsed.Approximate))) return null;
            first=parsed;
            count++;
        }
        return count>=2 ? first : null;
    }
    internal static IEnumerable<long> Candidates(string html,IEnumerable<long> hints,DateTime now,string account="thsottiaux") {
        var ids=new HashSet<long>();
        string marker="<script id=\"__NEXT_DATA__\"";
        int start=html==null?-1:html.IndexOf(marker,StringComparison.Ordinal);
        if(start>=0) {
            start=html.IndexOf('>',start)+1;
            int end=html.IndexOf("</script>",start,StringComparison.Ordinal);
            if(start>0 && end>start) {
                var entries=Field(Json(html.Substring(start,end-start)),"props","pageProps","timeline","entries") as object[];
                if(entries!=null) foreach(var entry in entries) {
                    var tweet=Field(entry,"content","tweet");
                    long id;
                    if(String.Equals(Field(tweet,"user","screen_name") as string,account,StringComparison.OrdinalIgnoreCase) &&
                       Regex.IsMatch(Field(tweet,"full_text") as string ?? "",@"(?i)\bresets?\b") &&
                       long.TryParse(Field(tweet,"id_str") as string,out id)) ids.Add(id);
                }
            }
        }
        if(hints!=null) ids.UnionWith(hints);
        return ids.Where(id=>id>0 && Published(id)<=now && Published(id)>=now.AddDays(-3)).OrderByDescending(id=>id).Take(4);
    }
    public static ResetNotice Fetch(string account="thsottiaux") {
        try {
            string timeline=ResetNotice.Read("https://syndication.twitter.com/srv/timeline-profile/screen-name/"+account);
            var copies=account!="thsottiaux" ? new Dictionary<long,List<string>>() : Copies(ResetNotice.Read("https://codex-resets.com/api/v1/status"),
                ResetNotice.Read("https://gpt-resets.com/api/v1/status"),
                ResetNotice.Read("https://tibosay.com/api/codex/v1/status"));
            foreach(long id in Candidates(timeline,copies.Keys,DateTime.UtcNow,account)) {
                string url="https://publish.twitter.com/oembed?url="+Uri.EscapeDataString("https://x.com/"+account+"/status/"+id)+"&omit_script=true";
                var json=ResetNotice.Read(url);
                var result=FromEmbed(json,id,DateTime.UtcNow,account);
                if(json==null && copies.ContainsKey(id)) result=Consensus(copies[id],Published(id),DateTime.UtcNow);
                if(result!=null) return result;
            }
        } catch(TimeZoneNotFoundException) {} catch(InvalidTimeZoneException) {}
        return null;
    }
}
