import Foundation

struct ResetFeed: Decodable {
    struct Notice: Decodable, Equatable {
        let providerId, product, status, scheduledFor, scheduleType, announcedAt: String?
    }
    let demoMode: Bool
    let dataSource: String
    let announcements: [Notice]
    static let client = UUID().uuidString.lowercased()
    static func local(_ date:Date,_ now:Date) -> String {
        let format = DateFormatter()
        format.locale = Locale(identifier:"en_US_POSIX")
        let days = Calendar.current.dateComponents([.day],from:Calendar.current.startOfDay(for:now),to:Calendar.current.startOfDay(for:date)).day
        format.dateFormat = days == 0 ? "HH:mm" : days == 1 ? "明日 HH:mm" : "MM/dd HH:mm"
        return format.string(from:date)
    }
    func label(_ now:Date) -> String {
        let iso = ISO8601DateFormatter()
        let fractional = ISO8601DateFormatter()
        fractional.formatOptions = [.withInternetDateTime,.withFractionalSeconds]
        var earliest: Date?
        var selected = Date.distantPast
        var kind: String?
        for item in announcements {
            let stamp = item.announcedAt ?? ""
            let published = fractional.date(from:stamp) ?? iso.date(from:stamp) ?? .distantPast
            guard item.providerId == "chatgpt", item.product == "Codex", published <= now, published >= selected else { continue }
            if item.status == "withdrawn" {
                selected = published
                earliest = nil
                continue
            }
            guard item.status == "scheduled", let target = item.scheduledFor,
                  let date = iso.date(from:target) ?? fractional.date(from:target),
                  date > now, published > selected || date < (earliest ?? .distantFuture) else { continue }
            selected = published
            earliest = date
            kind = item.scheduleType
        }
        guard let date = earliest else { return "暂无" }
        return (kind == "approximate" ? "约" : "") + Self.local(date,now) + (kind == "deadline" ? "前" : "")
    }
    static func fetch(_ done:@escaping (ResetFeed?) -> Void) {
        var request = URLRequest(url:URL(string:"https://api.resets.page/api/monitor/snapshot")!,timeoutInterval:10)
        request.setValue(client,forHTTPHeaderField:"X-Client-Id")
        URLSession.shared.dataTask(with:request) { data,response,_ in
            guard (response as? HTTPURLResponse)?.statusCode == 200,
                  let data = data, data.count <= 2097152,
                  let feed = try? JSONDecoder().decode(Self.self,from:data),
                  !feed.demoMode, feed.dataSource == "remote-api" else { done(nil); return }
            done(feed)
        }.resume()
    }
}
