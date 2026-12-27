import Foundation

/// What a ghost's folder says about it, for sorting. Nil and zero mean "not known" or "none".
public struct GhostFacts: Sendable, Equatable {
    /// The newest picture or description its author packed. Files the ghost saves later don't count.
    public var made: Date?
    public var added: Date?
    public var size: Int64 = 0
    /// All its shells, or zero if it only has its usual one.
    public var outfits = 0
    public var poses = 0
    /// The size of its dictionaries, a rough guide to how much it says.
    public var dialogue: Int64 = 0

    public init() {}

    public static func measure(_ ghost: LibraryGhost) -> GhostFacts {
        measure(ghost.directory, shellName: ghost.shellDirectory.lastPathComponent)
    }

    static func measure(_ directory: URL, shellName: String) -> GhostFacts {
        var facts = GhostFacts()
        let values = try? directory.resourceValues(forKeys: [.addedToDirectoryDateKey, .creationDateKey])
        facts.added = values?.addedToDirectoryDate ?? values?.creationDate

        guard let files = FileManager.default.enumerator(atPath: directory.path) else { return facts }
        let earliest = Date(timeIntervalSince1970: 883_612_800) // 1998, before the first ghosts
        let now = Date()
        var poses = Set<Int>()
        var shells = Set<String>()
        while let path = files.nextObject() as? String {
            guard let attributes = files.fileAttributes, attributes[.type] as? FileAttributeType == .typeRegular else { continue }
            let size = (attributes[.size] as? NSNumber)?.int64Value ?? 0
            facts.size += size

            let parts = path.lowercased().split(separator: "/").map(String.init)
            guard let file = parts.last else { continue }
            let kind = (file as NSString).pathExtension
            let stem = (file as NSString).deletingPathExtension
            let isPicture = pictures.contains(kind)
            let isDescription = kind == "txt" && descriptions.contains { stem.hasPrefix($0) }

            if isPicture || isDescription, let date = attributes[.modificationDate] as? Date, date >= earliest, date <= now {
                facts.made = max(facts.made ?? date, date)
            }
            if parts.count == 3, parts[0] == "shell" {
                let surface = isPicture ? surfaceNumber(stem) : nil
                if surface != nil || (isDescription && stem.hasPrefix("surface")) { shells.insert(parts[1]) }
                if parts[1] == shellName.lowercased() {
                    if let surface { poses.insert(surface) }
                    if kind == "txt", stem.hasPrefix("surfaces") { poses.formUnion(definedSurfaces(in: directory.appending(path: path))) }
                }
            }
            if parts.count > 2, parts[0] == "ghost", parts[1] == "master", !parts.contains("profile"),
               scripts.contains(kind), !notScripts.contains(where: { stem.hasPrefix($0) }) {
                facts.dialogue += size
            }
        }
        facts.poses = poses.count
        facts.outfits = shells.count > 1 ? shells.count : 0
        return facts
    }

    private static let pictures: Set<String> = ["png", "bmp", "gif", "jpg", "dgp", "ddp"]
    private static let scripts: Set<String> = ["txt", "dic", "kis", "ayc", "lua"]
    private static let descriptions = ["descript", "install", "readme", "surface"]
    private static let notScripts = ["descript", "install", "readme", "surface", "updates", "delete", "thumbnail", "license"]

    /// The number in "surface0010", or nil if there is anything else in the name.
    private static func surfaceNumber(_ name: String) -> Int? {
        guard name.hasPrefix("surface") else { return nil }
        let digits = name.dropFirst("surface".count)
        return digits.allSatisfy(\.isASCII) ? Int(digits) : nil
    }

    private static func definedSurfaces(in file: URL) -> Set<Int> {
        // Only plain ASCII matters here, and Latin-1 can read any bytes.
        guard let data = try? Data(contentsOf: file), let text = String(data: data, encoding: .isoLatin1) else { return [] }
        var found = Set<Int>()
        for line in text.split(whereSeparator: \.isNewline) {
            let name = line.prefix { $0 != "{" }.trimmingCharacters(in: .whitespaces).lowercased()
            if let number = surfaceNumber(name) { found.insert(number) }
        }
        return found
    }
}

/// Favorites, and what was used when. Ghosts are known by folder name, as in Utatane.
public struct GhostMarks: Sendable, Equatable, Codable {
    public private(set) var favorites: Set<String> = []
    public private(set) var lastUsed: [String: Date] = [:]
    public private(set) var timesOpened: [String: Int] = [:]

    public init() {}

    public func isFavorite(_ id: String) -> Bool { favorites.contains(id) }

    public mutating func toggleFavorite(_ id: String) {
        if favorites.remove(id) == nil { favorites.insert(id) }
    }

    /// The user opened this ghost from the library.
    public mutating func opened(_ id: String, at date: Date = Date()) {
        timesOpened[id, default: 0] += 1
        lastUsed[id] = date
    }

    /// The ghost is running, however it was started. Returns whether anything worth saving changed.
    public mutating func seen(_ id: String, at date: Date = Date()) -> Bool {
        if let last = lastUsed[id], date.timeIntervalSince(last) < 60 { return false }
        lastUsed[id] = date
        return true
    }
}

public enum GhostSort: String, CaseIterable, Identifiable, Sendable {
    case name, author, made, added, lastUsed, timesOpened, size, outfits, poses, dialogue, favorites

    public var id: String { rawValue }

    public var title: String {
        switch self {
        case .name: "Name"
        case .author: "Author"
        case .made: "Date Made"
        case .added: "Date Added"
        case .lastUsed: "Last Used"
        case .timesOpened: "Times Opened"
        case .size: "Size"
        case .outfits: "Outfits"
        case .poses: "Poses"
        case .dialogue: "Amount of Dialogue"
        case .favorites: "Favorites"
        }
    }

    /// Whether the value comes from `GhostFacts`, which takes a while with many ghosts.
    public var needsFacts: Bool {
        switch self {
        case .made, .added, .size, .outfits, .poses, .dialogue: true
        case .name, .author, .lastUsed, .timesOpened, .favorites: false
        }
    }

    /// Names start at A; everything else starts with the newest, largest or most.
    public var startsDescending: Bool { self != .name && self != .author }

    public func directionTitle(descending: Bool) -> String {
        switch self {
        case .name, .author: descending ? "Z to A" : "A to Z"
        case .made, .added, .lastUsed: descending ? "Newest First" : "Oldest First"
        case .size: descending ? "Largest First" : "Smallest First"
        case .timesOpened, .outfits, .poses: descending ? "Most First" : "Fewest First"
        case .dialogue: descending ? "Most First" : "Least First"
        case .favorites: descending ? "Favorites First" : "Favorites Last"
        }
    }

    /// Ghosts without a value come last in both directions, and equal ones stay in name order.
    public func sorted(_ ghosts: [LibraryGhost], descending: Bool, facts: [String: GhostFacts], marks: GhostMarks) -> [LibraryGhost] {
        let byName = ghosts.sorted { $0.name.localizedStandardCompare($1.name) == .orderedAscending }
        if self == .name { return descending ? Array(byName.reversed()) : byName }

        var known: [Entry] = []
        var unknown: [LibraryGhost] = []
        for (place, ghost) in byName.enumerated() {
            if let found = value(of: ghost, facts: facts[ghost.id] ?? GhostFacts(), marks: marks) {
                known.append(Entry(ghost: ghost, place: place, value: found))
            } else {
                unknown.append(ghost)
            }
        }
        known.sort { first, second in
            switch first.value.compare(second.value) {
            case .orderedSame: return first.place < second.place
            case .orderedAscending: return !descending
            case .orderedDescending: return descending
            }
        }
        return known.map { $0.ghost } + unknown
    }

    /// What a card says under the name while the list is sorted this way.
    public func caption(for ghost: LibraryGhost, facts: GhostFacts, marks: GhostMarks) -> String? {
        switch self {
        case .name, .favorites: nil
        case .author: ghost.author ?? "Author not known"
        case .made: Self.day(facts.made) ?? "Date not known"
        case .added: Self.day(facts.added) ?? "Date not known"
        case .lastUsed: Self.day(marks.lastUsed[ghost.id]) ?? "Not used yet"
        case .timesOpened: marks.timesOpened[ghost.id].map { $0 == 1 ? "Opened once" : "Opened \($0) times" } ?? "Not opened here yet"
        case .size: facts.size > 0 ? Self.weight(facts.size) : "Size not known"
        case .outfits: facts.outfits > 0 ? "\(facts.outfits) outfits" : "No other outfits"
        case .poses: facts.poses == 0 ? "No poses found" : facts.poses == 1 ? "1 pose" : "\(facts.poses) poses"
        case .dialogue: facts.dialogue > 0 ? "\(Self.weight(facts.dialogue)) of dialogue" : "No dialogue found"
        }
    }

    public static func day(_ date: Date?) -> String? { date?.formatted(date: .abbreviated, time: .omitted) }
    public static func weight(_ bytes: Int64) -> String { bytes.formatted(.byteCount(style: .file)) }

    private struct Entry {
        let ghost: LibraryGhost
        let place: Int
        let value: Value
    }

    private enum Value {
        case text(String)
        case number(Double)

        func compare(_ other: Value) -> ComparisonResult {
            switch (self, other) {
            case let (.text(mine), .text(theirs)): return mine.localizedStandardCompare(theirs)
            case let (.number(mine), .number(theirs)): return mine < theirs ? .orderedAscending : mine > theirs ? .orderedDescending : .orderedSame
            default: return .orderedSame
            }
        }
    }

    private func value(of ghost: LibraryGhost, facts: GhostFacts, marks: GhostMarks) -> Value? {
        switch self {
        case .name: return .text(ghost.name)
        case .author: return ghost.author.map { .text($0) }
        case .made: return facts.made.map { .number($0.timeIntervalSince1970) }
        case .added: return facts.added.map { .number($0.timeIntervalSince1970) }
        case .lastUsed: return marks.lastUsed[ghost.id].map { .number($0.timeIntervalSince1970) }
        case .timesOpened: return marks.timesOpened[ghost.id].map { .number(Double($0)) }
        case .size: return facts.size > 0 ? .number(Double(facts.size)) : nil
        case .outfits: return facts.outfits > 0 ? .number(Double(facts.outfits)) : nil
        case .poses: return facts.poses > 0 ? .number(Double(facts.poses)) : nil
        case .dialogue: return facts.dialogue > 0 ? .number(Double(facts.dialogue)) : nil
        case .favorites: return .number(marks.isFavorite(ghost.id) ? 1 : 0)
        }
    }
}
