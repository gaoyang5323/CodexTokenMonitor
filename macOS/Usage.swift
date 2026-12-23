import Foundation

typealias Object = [String: Any]

struct Sample {
    var start = Date.distantPast
    var first: Double?
    var output = 0
    var seconds = 0.0
    var running = false
    var label: String {
        let rate = seconds > 0 && output > 0 ? String(format: "%.1f", Double(output)/seconds) : "—"
        let delay = first.map { String(format: "%.1fs", $0) } ?? "—"
        return "ϟ  \(rate) t/s    │    TTFT  \(delay)"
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
            sample = Sample(start: date, first: sample.first, running: true)
        case "token_count":
            guard let info = p["info"] as? Object,
                  let total = (info["total_token_usage"] as? Object)?["output_tokens"] as? Int,
                  let last = (info["last_token_usage"] as? Object)?["output_tokens"] as? Int,
                  total >= 0, last >= 0, total != previous else { return }
            let add = previous.map { total > $0 ? total - $0 : last } ?? last
            previous = total
            guard sample.running else { return }
            sample.output += add
            sample.seconds = date.timeIntervalSince(sample.start)
        case "task_complete", "turn_aborted":
            guard sample.running, id == nil || turn == nil || turn == id else { return }
            sample.running = false
            sample.seconds = (p["duration_ms"] as? Double).map { $0/1000 } ?? date.timeIntervalSince(sample.start)
            if let ms = p["time_to_first_token_ms"] as? Double, ms >= 0 { sample.first = ms/1000 }
        default: break
        }
    }
}

final class LogReader {
    private var sessions = [URL: Session]()
    private var refresh = Date.distantPast
    func latest() -> String {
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
        var best = Sample()
        for (url,session) in sessions {
            guard let size = (try? fm.attributesOfItem(atPath: url.path)[.size]) as? Int else { continue }
            try? session.update(url, size: size)
            if session.sample.start > best.start { best = session.sample }
        }
        return best.label
    }
}
