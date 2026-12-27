import Foundation

typealias Object = [String: Any]

struct Sample {
    var start = Date.distantPast
    var first: Double?
    var output = 0
    var seconds = 0.0
    var running = false
    var rate: Double?
    var rateAt = Date.distantPast
    var firstAt = Date.distantPast
    var quotaAt = Date.distantPast
    var quota: String?
    var expires = Date.distantPast
    var recovered = Date.distantPast
    var windowMinutes = 0
    var usedPercent = 0.0
    var plan: String?
    var notice: ResetFeed?
    mutating func remember(_ other: Sample) {
        if other.rateAt > rateAt { rate = other.rate; rateAt = other.rateAt }
        if other.firstAt > firstAt { first = other.first; firstAt = other.firstAt }
        if other.quotaAt > quotaAt {
            recovered = other.recovered; windowMinutes = other.windowMinutes; usedPercent = other.usedPercent; plan = other.plan
            quota = other.quota; expires = other.expires; quotaAt = other.quotaAt
        }
    }
    mutating func updateRate(_ date: Date) {
        if seconds > 0 && output > 0 { rate = Double(output)/seconds; rateAt = date }
    }
    mutating func limits(_ limits: Object, at date: Date) {
        guard limits["limit_id"] as? String == "codex" else { return }
        for key in ["primary","secondary"] {
            guard let w = limits[key] as? Object,
                  let m = w["window_minutes"] as? Int, m > 0,
                  let used = w["used_percent"] as? Double, (0...100).contains(used),
                  let reset = w["resets_at"] as? Double, reset > date.timeIntervalSince1970 else { continue }
            guard date >= quotaAt else { return }
            let currentPlan = limits["plan_type"] as? String
            if m != windowMinutes || currentPlan != plan || expires <= date { recovered = .distantPast }
            else if date > quotaAt && date.timeIntervalSince(quotaAt) <= 3600 && expires.timeIntervalSince(date) > 300 &&
                    used <= 10 && usedPercent-used >= 30 { recovered = date }
            usedPercent = used
            windowMinutes = m
            plan = currentPlan
            let period = m == 10080 ? "周" : (m % 60 == 0 ? "\(m/60)h" : "\(m)m")
            quota = period + " 余 " + String(format:"%.1f",100-used).replacingOccurrences(of:".0",with:"") + "%"
            quotaAt = date
            expires = Date(timeIntervalSince1970:reset)
            return
        }
    }
    func quotaText(at date: Date) -> String {
        guard let quota = quota else { return "额度待测" }
        return (date >= expires ? "上次" : "") + quota
    }
    var label: String { metrics(ToolbarSettings()) }
    func metrics(_ settings:ToolbarSettings) -> String {
        let speed = rate.map { String(format:"%.1f t/s",$0) } ?? "待测"
        let delay = first.map { String(format:"%.1fs",$0) } ?? "待测"
        var items = [String]()
        let show = settings.shown
        if show[0] && show[1] {
            items.append("ϟ " + speed.replacingOccurrences(of:" t/s",with:"") + " · " + delay)
        } else if show[0] { items.append("ϟ " + speed) }
        else if show[1] { items.append("TTFT " + delay) }
        let now = Date()
        var amount = show[2] ? quotaText(at:now) : ""
        if show[5] {
            amount += show[2] ? " · " : "个人 "
            if expires > now && now >= recovered && now.timeIntervalSince(recovered) < 600 { amount += "疑似恢复 · " }
            amount += (expires > now ? ResetFeed.local(expires,now) : "待更新")
        }
        if !amount.isEmpty { items.append(amount) }
        if show[6], let time = notice?.label(now), time != "暂无" { items.append("官方 " + time) }
        return items.joined(separator:"  │  ")
    }
}

final class Session {
    var sample = Sample()
    private var offset: UInt64 = 0
    private var tail = Data()
    private var skip = false
    private var desktop: Bool?
    private var previous: Int?
    private var turn: String?
    static let dateParser: ISO8601DateFormatter = {
        let parser = ISO8601DateFormatter()
        parser.formatOptions = [.withInternetDateTime, .withFractionalSeconds]
        return parser
    }()

    func update(_ url: URL, size: Int) throws {
        if size < offset {
            offset = 0; tail.removeAll(); skip = false; desktop = nil
            sample = Sample(); previous = nil; turn = nil
        }
        guard desktop != false, size > offset else { return }
        let file = try FileHandle(forReadingFrom: url)
        defer { try? file.close() }
        try file.seek(toOffset: offset)
        while let block = try file.read(upToCount: 65536), !block.isEmpty {
            offset += UInt64(block.count)
            tail.append(block)
            while let end = tail.firstIndex(of: 10) {
                let line = tail[..<end]
                if !skip && line.count <= 131072 { parse(Data(line)) }
                tail.removeSubrange(...end)
                skip = false
                if desktop == false { return }
            }
            if tail.count > 131072 { skip = true; tail.removeAll() }
        }
    }

    func parse(_ data: Data) {
        guard let root = (try? JSONSerialization.jsonObject(with: data)) as? Object,
              let p = root["payload"] as? Object else { return }
        if root["type"] as? String == "session_meta" {
            desktop = p["originator"] as? String == "Codex Desktop" && p["source"] is String &&
                (p["thread_source"] as? String ?? "user") == "user"
            return
        }
        guard desktop == true, root["type"] as? String == "event_msg",
              let time = root["timestamp"] as? String,
              let date = Self.dateParser.date(from: time) ?? ISO8601DateFormatter().date(from: time) else { return }
        let id = p["turn_id"] as? String
        switch p["type"] as? String {
        case "task_started":
            if id != nil && turn == id { return }
            turn = id
            sample.start = date; sample.running = true; sample.output = 0; sample.seconds = 0
        case "token_count":
            if let limits = p["rate_limits"] as? Object { sample.limits(limits,at:date) }
            guard let info = p["info"] as? Object,
                  let total = (info["total_token_usage"] as? Object)?["output_tokens"] as? Int,
                  let last = (info["last_token_usage"] as? Object)?["output_tokens"] as? Int,
                  total >= 0, last >= 0, total != previous else { return }
            let add = previous.map { total > $0 ? total - $0 : last } ?? last
            previous = total
            guard sample.running else { return }
            sample.output += add
            sample.seconds = date.timeIntervalSince(sample.start)
            sample.updateRate(date)
        case "task_complete", "turn_aborted":
            guard sample.running, id == nil || turn == nil || turn == id else { return }
            sample.running = false
            sample.seconds = (p["duration_ms"] as? Double).map { $0/1000 } ?? date.timeIntervalSince(sample.start)
            sample.updateRate(date)
            if let ms = p["time_to_first_token_ms"] as? Double, ms >= 0 { sample.first = ms/1000; sample.firstAt = date }
        default: break
        }
    }
}

final class LogReader {
    private var sessions = [URL: Session]()
    private var best = Sample()
    private var refresh = Date.distantPast
    func latest() -> Sample {
        let fm = FileManager.default
        if Date() >= refresh {
            let home = ProcessInfo.processInfo.environment["CODEX_HOME"].map { URL(fileURLWithPath: $0) }
                ?? fm.homeDirectoryForCurrentUser.appendingPathComponent(".codex")
            let files = fm.enumerator(at: home.appendingPathComponent("sessions"),
                                      includingPropertiesForKeys: [.contentModificationDateKey])
            var list = [(URL, Date)]()
            while let url = files?.nextObject() as? URL {
                if url.pathExtension == "jsonl", url.lastPathComponent.hasPrefix("rollout-"),
                   let date = try? url.resourceValues(forKeys: [.contentModificationDateKey]).contentModificationDate {
                    list.append((url,date))
                }
            }
            var next = [URL: Session]()
            for (url,_) in list.sorted(by: { $0.1 > $1.1 }).prefix(80) { next[url] = sessions[url] ?? Session() }
            sessions = next
            refresh = Date().addingTimeInterval(5)
        }
        for (url,session) in sessions {
            guard let size = (try? fm.attributesOfItem(atPath: url.path)[.size]) as? Int else { continue }
            try? session.update(url, size: size)
            best.remember(session.sample)
        }
        return best
    }
}
