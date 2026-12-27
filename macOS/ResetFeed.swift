import Foundation

struct ResetFeed: Decodable {
    struct Notice: Decodable {
        let providerId, product, status, scheduledFor, scheduleType: String?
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
        var deadline = false
        for item in announcements {
            guard item.providerId == "chatgpt", item.product == "Codex", item.status == "scheduled",
                  let stamp = item.scheduledFor,
                  let date = iso.date(from:stamp) ?? fractional.date(from:stamp),
                  date > now, date < (earliest ?? .distantFuture) else { continue }
            earliest = date
            deadline = item.scheduleType == "deadline"
        }
        guard let date = earliest else { return "暂无" }
        return Self.local(date,now) + (deadline ? "前" : "")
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
