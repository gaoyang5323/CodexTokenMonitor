using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text.RegularExpressions;
using System.Xml;

static class OfficialSources {
    public static readonly string[] Accounts={"OpenAI","OpenAIDevs","sama"};
    public const string Status="https://status.openai.com/feed.rss";
    public const string Changes="https://learn.chatgpt.com/docs/changelog/rss.xml";
    internal static ResetNotice Classify(string text,DateTime posted,DateTime now) {
        if(String.IsNullOrEmpty(text) || text.Length>12000 || posted>now || posted<now.AddDays(-3) ||
           !Regex.IsMatch(text,@"(?i)\bcodex\b") ||
           !Regex.IsMatch(text,@"(?i)\b(quotas?|limits?|usage|credits?)\b") ||
           Regex.IsMatch(text,@"(?i)\b(password|settings|context window|api keys?)\b")) return null;
        return XMonitor.Update(text,posted,now);
    }
    public static ResetNotice Parse(string xml,DateTime now) {
        if(String.IsNullOrEmpty(xml)) return null;
        var settings=new XmlReaderSettings { DtdProcessing=DtdProcessing.Prohibit, XmlResolver=null, MaxCharactersInDocument=8388608 };
        ResetNotice best=null;
        using(var reader=XmlReader.Create(new StringReader(xml),settings)) {
            while(reader.Read()) {
                if(reader.NodeType!=XmlNodeType.Element || reader.LocalName!="item") continue;
                var doc=new XmlDocument { XmlResolver=null };
                using(var subtree=reader.ReadSubtree()) doc.Load(subtree);
                var item=doc.DocumentElement;
                DateTime posted;
                if(item==null || item["pubDate"]==null || !DateTime.TryParse(item["pubDate"].InnerText,
                    CultureInfo.InvariantCulture,DateTimeStyles.AdjustToUniversal|DateTimeStyles.AssumeUniversal,out posted) ||
                    posted>now || posted<now.AddDays(-3) || (best!=null && best.Posted>=posted)) continue;
                string title=item["title"]==null?"":item["title"].InnerText;
                var content=item["content:encoded"] ?? item["description"];
                string body=content==null?"":content.InnerText;
                if(body.Length>100000) continue;
                string text=WebUtility.HtmlDecode(Regex.Replace(body,"<[^>]{1,1000}>"," "));
                var result=Classify(title+" "+text,posted,now);
                if(result!=null) best=result;
            }
        }
        return best;
    }
    public static ResetNotice Fetch(string url) {
        try { return Parse(ResetNotice.Read(url,false,url==Changes?8388608:1048576),DateTime.UtcNow); }
        catch(XmlException) {} catch(TimeZoneNotFoundException) {} catch(InvalidTimeZoneException) {}
        return null;
    }
}
