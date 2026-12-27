import Foundation

enum XMonitor {
    static let profile = "https://x.com/thsottiaux"
    static func read(_ url:String,limit:Int=2097152) async -> Data? {
        guard let target = URL(string:url),
              let (data,response) = try? await URLSession.shared.data(for:URLRequest(url:target,timeoutInterval:10)),
              (response as? HTTPURLResponse)?.statusCode == 200, data.count <= limit else { return nil }
        return data
    }
    static func object(_ data:Data?) -> Object {
        guard let data = data else { return [:] }
        return (try? JSONSerialization.jsonObject(with:data)) as? Object ?? [:]
    }
    static func field(_ root:Object,_ path:String...) -> Object {
        path.reduce(root) { ($0[$1] as? Object) ?? [:] }
    }
    static func published(_ id:Int64) -> Date {
        Date(timeIntervalSince1970:Double((id >> 22) + 1288834974657)/1000)
    }
    static func parse(_ body:String,posted:Date,now:Date) -> ResetFeed.Notice? {
        let text = body.lowercased()
        guard text.count <= 12000, posted <= now, now.timeIntervalSince(posted) <= 259200,
              text.range(of:#"\bresets?\b"#,options:.regularExpression) != nil,
              text.range(of:#"\b(no|not|never|won't|cancel\w*|postpon\w*|yesterday|maybe|might)\b|\?"#,options:.regularExpression) == nil,
              let zone = TimeZone(identifier:"America/Los_Angeles") else { return nil }
        let clock = try! NSRegularExpression(pattern:#"\b(?:(by|before|at|around)\s+)?(1[0-2]|[1-9])(?::([0-5]\d))?\s*([ap])\.?m\.?\s*(?:\(\s*)?(pst|pdt|pt|pacific(?: time)?)\b"#)
        let days = try! NSRegularExpression(pattern:#"\b(today|tomorrow|tonight)\b"#)
        let range = NSRange(text.startIndex...,in:text)
        let dates = days.matches(in:text,range:range)
        let matches = clock.matches(in:text,range:range)
        guard dates.count == 1, matches.count == 1 else { return nil }
        func group(_ index:Int) -> String {
            guard let r = Range(matches[0].range(at:index),in:text) else { return "" }
            return String(text[r])
        }
        var calendar = Calendar(identifier:.gregorian)
        calendar.timeZone = zone
        let hour = (Int(group(2)) ?? 0)%12 + (group(4) == "p" ? 12 : 0)
        let minute = Int(group(3)) ?? 0
        let delta = text.contains("tomorrow") ? 1 : 0
        guard let day = calendar.date(byAdding:.day,value:delta,to:posted),
              let date = calendar.date(bySettingHour:hour,minute:minute,second:0,of:day,matchingPolicy:.strict),
              calendar.isDate(day,inSameDayAs:date), date > now else { return nil }
        let offset = zone.secondsFromGMT(for:date)
        if (group(5) == "pst" && offset != -28800) || (group(5) == "pdt" && offset != -25200) { return nil }
        return ResetFeed.Notice(providerId:"chatgpt",product:"Codex",status:"scheduled",
            scheduledFor:ISO8601DateFormatter().string(from:date),
            scheduleType:["by","before"].contains(group(1)) ? "deadline" : group(1) == "around" ? "approximate" : "exact",
            announcedAt:ISO8601DateFormatter().string(from:posted))
    }
    static func update(_ body:String,posted:Date,now:Date) -> ResetFeed.Notice? {
        if let next = parse(body,posted:posted,now:now) { return next }
        let text = body.lowercased()
        guard text.count <= 12000, posted <= now, now.timeIntervalSince(posted) <= 259200,
              text.range(of:#"\b(not|never|another|tomorrow|next|maybe)\b|\?"#,options:.regularExpression) == nil,
              text.range(of:#"\b(?:codex|global|plus|limits?)\b.{0,48}\breset\b.{0,32}\b(?:cancelled|canceled|postponed|completed|done)\b"#,options:.regularExpression) != nil else { return nil }
        return ResetFeed.Notice(providerId:"chatgpt",product:"Codex",status:"withdrawn",scheduledFor:nil,
                                scheduleType:nil,announcedAt:ISO8601DateFormatter().string(from:posted))
    }
    static func consensus(_ copies:[String],posted:Date,now:Date) -> ResetFeed.Notice? {
        guard copies.count >= 2, let first = update(copies[0],posted:posted,now:now) else { return nil }
        for copy in copies.dropFirst() {
            guard update(copy,posted:posted,now:now) == first else { return nil }
        }
        return first
    }
    static func fetch(account:String="thsottiaux") async -> ResetFeed.Notice? {
        let profile = "https://x.com/" + account
        var ids = Set<Int64>()
        if let data = await read("https://syndication.twitter.com/srv/timeline-profile/screen-name/" + account),
           let html = String(data:data,encoding:.utf8),
           let start = html.range(of:#"<script id="__NEXT_DATA__"[^>]*>"#,options:.regularExpression),
           let end = html[start.upperBound...].range(of:"</script>") {
            let root = object(Data(html[start.upperBound..<end.lowerBound].utf8))
            let timeline = field(root,"props","pageProps","timeline")
            for entry in timeline["entries"] as? [Object] ?? [] {
                let tweet = field(entry,"content","tweet")
                if (field(tweet,"user")["screen_name"] as? String)?.lowercased() == account.lowercased(),
                   let text = tweet["full_text"] as? String, text.lowercased().contains("reset"),
                   let id = Int64(tweet["id_str"] as? String ?? "") { ids.insert(id) }
            }
        }
        var copies = [Int64:[String]]()
        let endpoints = account == "thsottiaux" ? ["https://codex-resets.com/api/v1/status","https://gpt-resets.com/api/v1/status","https://tibosay.com/api/codex/v1/status"] : []
        for endpoint in endpoints {
            let index = object(await read(endpoint))
            var seen = Set<Int64>()
            for key in ["scheduled_reset","latest_reset"] {
                let item = field(index,"data",key)
                let source = field(item,"source")
                let author = (source["author"] ?? item["author"]) as? String
                let url = (source["url"] ?? item["tweet_url"]) as? String
                guard author == "thsottiaux", let raw = (item["id"] ?? item["tweet_id"]) as? String,
                      let id = Int64(raw), url == profile + "/status/" + String(id),
                      let text = item["text"] as? String, text.count <= 12000,
                      text.lowercased().contains("reset"), seen.insert(id).inserted else { continue }
                ids.insert(id)
                copies[id,default:[]].append(text)
            }
        }
        let now = Date()
        for id in ids.filter({ (0...259200).contains(now.timeIntervalSince(published($0))) }).sorted(by:>).prefix(4) {
            let link = profile + "/status/" + String(id)
            let response = await read("https://publish.twitter.com/oembed?url=https%3A%2F%2Fx.com%2F\(account)%2Fstatus%2F\(id)&omit_script=true")
            if response == nil, let fallback = consensus(copies[id] ?? [],posted:published(id),now:now) { return fallback }
            let post = object(response)
            guard (post["author_url"] as? String)?.lowercased() == profile.lowercased(), (post["url"] as? String)?.lowercased() == link.lowercased(),
                  let html = post["html"] as? String, html.count < 65536,
                  let paragraph = html.range(of:#"(?s)<p\b[^>]*>.*?</p>"#,options:.regularExpression) else { continue }
            let body = String(html[paragraph]).replacingOccurrences(of:"<[^>]+>",with:" ",options:.regularExpression)
                .replacingOccurrences(of:"&#39;",with:"'")
            if account != "thsottiaux" && !OfficialSources.relevant(body) { continue }
            if let notice = update(body,posted:published(id),now:now) { return notice }
        }
        return nil
    }
}
