import Foundation

final class OfficialSources: NSObject, XMLParserDelegate {
    static let accounts = ["OpenAI","OpenAIDevs","sama"]
    static let status = "https://status.openai.com/feed.rss"
    static let changes = "https://learn.chatgpt.com/docs/changelog/rss.xml"
    static func relevant(_ text:String) -> Bool {
        let value = text.lowercased()
        return value.range(of:#"\bcodex\b"#,options:.regularExpression) != nil &&
            value.range(of:#"\b(quotas?|limits?|usage|credits?)\b"#,options:.regularExpression) != nil &&
            value.range(of:#"\b(password|settings|context window|api keys?)\b"#,options:.regularExpression) == nil
    }
    static func fetch(_ url:String) async -> ResetFeed.Notice? {
        guard let data = await XMonitor.read(url,limit:8388608) else { return nil }
        let delegate = OfficialSources()
        let parser = XMLParser(data:data)
        parser.shouldResolveExternalEntities = false
        parser.delegate = delegate
        return parser.parse() ? delegate.latest : nil
    }
    private var latest: ResetFeed.Notice?
    private var stamp = Date.distantPast
    private var fields = [String:String]()
    private var key = ""
    private let date: DateFormatter = {
        let f = DateFormatter()
        f.locale = Locale(identifier:"en_US_POSIX")
        f.dateFormat = "EEE, dd MMM yyyy HH:mm:ss zzz"
        return f
    }()
    func parser(_ parser:XMLParser,didStartElement name:String,namespaceURI:String?,qualifiedName:String?,attributes:[String:String]) {
        if name == "item" { fields.removeAll() }
        key = name
    }
    func parser(_ parser:XMLParser,foundCharacters string:String) {
        if ["title","description","content:encoded","pubDate"].contains(key) {
            fields[key,default:""] += string
        }
    }
    func parser(_ parser:XMLParser,foundCDATA data:Data) {
        self.parser(parser,foundCharacters:String(decoding:data,as:UTF8.self))
    }
    func parser(_ parser:XMLParser,didEndElement name:String,namespaceURI:String?,qualifiedName:String?) {
        key = ""
        guard name == "item", let posted = date.date(from:fields["pubDate"] ?? ""), posted > stamp,
              Date().timeIntervalSince(posted) <= 259200 else { return }
        let body = fields["content:encoded"] ?? fields["description"] ?? ""
        guard body.count <= 100000 else { return }
        let text = (fields["title"] ?? "") + " " + body.replacingOccurrences(of:"<[^>]{1,1000}>",with:" ",options:.regularExpression)
        guard Self.relevant(text), let notice = XMonitor.update(text,posted:posted,now:Date()) else { return }
        latest = notice
        stamp = posted
    }
}
