import Foundation
import UtataneBalloon
import UtataneContent
import UtataneGhostKit

public typealias ContentType = NarContentType

/// One ghost, shell, balloon and so on, found in a folder or archive.
public struct FoundContent: Identifiable, Sendable, Hashable {
    public let type: ContentType
    public let name: String
    /// The unpacked files: the user's own folder, or a temporary copy from an archive.
    public let directory: URL
    /// What the user sees, such as "collection.zip › ghost.nar".
    public let source: String
    public let isUnpacked: Bool
    /// Folder name it is installed under.
    public let folderName: String
    /// Name of the ghost a shell or supplement says it is for.
    public let intendedGhost: String?
    public let bundledBalloons: [String]
    /// Why Utatane cannot use it.
    public let problem: String?
    let metadata: [String: String]
    public var id: URL { directory }

    /// Utatane can use it from the user's own folder.
    public var canBeLinked: Bool { isUnpacked && (type == .ghost || type == .balloon) }

    /// Folder inside the ghost, and the name to install it under.
    var bundledBalloonFolders: [(source: String, name: String)] {
        metadata.keys.sorted().compactMap { key in
            guard key.hasPrefix("balloon"), key.hasSuffix(".directory"), !key.hasSuffix(".source.directory"), let name = metadata[key] else { return nil }
            let source = metadata[key.dropLast("directory".count) + "source.directory"] ?? name
            return (source.replacingOccurrences(of: "\\", with: "/"), name)
        }
    }
}

public struct ScanResult: Sendable {
    public struct Failure: Sendable, Hashable, Identifiable {
        public let source: String
        public let reason: String
        public var id: String { source }
    }

    public var items: [FoundContent] = []
    public var failures: [Failure] = []
}

public struct ContentScanner: Sendable {
    /// Everything unpacked by this scan; delete it with `cleanUp()`.
    public let workDirectory: URL
    static let prefix = "ghost-library-import-"

    public init() {
        workDirectory = FileManager.default.temporaryDirectory.appending(path: Self.prefix + UUID().uuidString, directoryHint: .isDirectory)
    }

    public func cleanUp() { Self.delete(workDirectory) }

    private static func delete(_ url: URL) {
        guard (try? FileManager.default.removeItem(at: url)) == nil, FileManager.default.fileExists(atPath: url.path) else { return }
        ArchiveReader.makeWritable(url)
        try? FileManager.default.removeItem(at: url)
    }

    /// Clears scans left behind by a crash.
    public static func cleanUpAbandoned() {
        let temporary = FileManager.default.temporaryDirectory
        for url in (try? FileManager.default.contentsOfDirectory(at: temporary, includingPropertiesForKeys: nil)) ?? []
            where url.lastPathComponent.hasPrefix(prefix) { delete(url) }
    }

    private struct Archive: Sendable {
        let url: URL
        let source: String
        /// Chosen by the user, a NAR, or inside a collection: worth reporting if it cannot be read.
        let isExpected: Bool
        let depth: Int
    }

    public func scan(_ urls: [URL], progress: @escaping @Sendable (Int, String) -> Void = { _, _ in }) async -> ScanResult {
        var result = ScanResult()
        var pending: [Archive] = []
        for url in urls.map(\.standardizedFileURL) {
            var isDirectory: ObjCBool = false
            guard FileManager.default.fileExists(atPath: url.path, isDirectory: &isDirectory) else { continue }
            if isDirectory.boolValue {
                walk(url, source: url.lastPathComponent, isUnpacked: true, archiveDepth: 0, into: &result, archives: &pending)
            } else {
                pending.append(Archive(url: url, source: url.lastPathComponent, isExpected: true, depth: 0))
            }
        }
        // A few at a time; each one is mostly waiting on the disk.
        var done = 0
        await withTaskGroup(of: (Archive, ScanResult, [Archive]).self) { group in
            var running = 0
            while true {
                while running < 4, !pending.isEmpty, !Task.isCancelled {
                    let archive = pending.removeFirst()
                    group.addTask { open(archive) }
                    running += 1
                }
                guard let (archive, found, nested) = await group.next() else { break }
                running -= 1
                done += 1
                result.items += found.items
                result.failures += found.failures
                pending += nested
                progress(done, archive.source)
            }
        }
        result.items.sort { ($0.type.order, $0.name.lowercased(), $0.source) < ($1.type.order, $1.name.lowercased(), $1.source) }
        result.failures.sort { $0.source < $1.source }
        return result
    }

    private func open(_ archive: Archive) -> (Archive, ScanResult, [Archive]) {
        var result = ScanResult()
        var nested: [Archive] = []
        // Nested archives are unpacked copies; free the space once read.
        defer { if archive.depth > 0 { try? FileManager.default.removeItem(at: archive.url) } }
        do {
            let listing = try ArchiveReader.list(archive.url)
            guard listing.names.contains(where: { Self.isRelevant($0, allowsArchives: archive.depth < 2) }) else {
                if archive.isExpected { result.failures.append(.init(source: archive.source, reason: "No ghosts, shells, balloons or other content found inside.")) }
                return (archive, result, [])
            }
            let directory = workDirectory.appending(path: UUID().uuidString, directoryHint: .isDirectory)
            try ArchiveReader.extract(archive.url, listing: listing, to: directory)
            let fallback = ((archive.source.components(separatedBy: " › ").last ?? "") as NSString).deletingPathExtension
            walk(directory, source: archive.source, isUnpacked: false, archiveDepth: archive.depth + 1, rootName: fallback, into: &result, archives: &nested)
            if archive.isExpected, result.items.isEmpty, nested.isEmpty {
                result.failures.append(.init(source: archive.source, reason: "No ghosts, shells, balloons or other content found inside."))
            }
        } catch {
            // Reaching the unpacking step means it did look like ghost content.
            let isRelevant = if case ArchiveReader.Failure.cannotExtract = error { true } else { false }
            if archive.isExpected || isRelevant { result.failures.append(.init(source: archive.source, reason: error.localizedDescription)) }
        }
        return (archive, result, nested)
    }

    /// Decides from file names alone, so unrelated archives are never unpacked.
    static func isRelevant(_ name: String, allowsArchives: Bool) -> Bool {
        let path = "/" + name.lowercased()
        return ["/install.txt", "/descript.txt", "/surfaces.txt", "/balloons0.png"].contains { path.hasSuffix($0) }
            || path.contains("/ghost/master/")
            || (allowsArchives && ["nar", "lzh", "zip", "7z", "rar"].contains((path as NSString).pathExtension))
    }

    // MARK: Folders

    private func walk(_ root: URL, source: String, isUnpacked: Bool, archiveDepth: Int, rootName: String? = nil,
                      into result: inout ScanResult, archives: inout [Archive]) {
        var queue: [(url: URL, depth: Int)] = [(root, 0)]
        var visited = 0
        var files: [URL] = []
        while !queue.isEmpty, visited < 20000, !Task.isCancelled {
            let (directory, depth) = queue.removeFirst()
            visited += 1
            let location = isUnpacked && directory != root ? "\(source)/\(directory.path.dropFirst(root.path.count + (root.path.hasSuffix("/") ? 0 : 1)))" : source
            let name = directory == root ? rootName ?? directory.lastPathComponent : directory.lastPathComponent
            if let content = Self.identify(directory, name: name, source: location, isUnpacked: isUnpacked) {
                result.items.append(content)
                if content.type == .ghost, content.problem == nil {
                    result.items += Self.undeclaredBalloons(in: content)
                }
                continue
            }
            for child in Self.children(of: directory) {
                if child.isDirectory {
                    if depth < 6, child.url.lastPathComponent != "__MACOSX", child.url.lastPathComponent != "node_modules" {
                        queue.append((child.url, depth + 1))
                    }
                } else if archiveDepth < 3, ArchiveReader.isArchive(child.url.lastPathComponent) {
                    files.append(child.url)
                }
            }
        }
        for file in files {
            let ext = file.pathExtension.lowercased()
            archives.append(Archive(url: file, source: isUnpacked ? file.lastPathComponent : "\(source) › \(file.lastPathComponent)",
                                    isExpected: ext == "nar" || (archiveDepth > 0 && ext != "exe"), depth: archiveDepth))
        }
    }

    private static func children(of directory: URL) -> [(url: URL, isDirectory: Bool)] {
        let keys: [URLResourceKey] = [.isDirectoryKey, .isPackageKey, .isSymbolicLinkKey]
        return ((try? FileManager.default.contentsOfDirectory(at: directory, includingPropertiesForKeys: keys, options: .skipsHiddenFiles)) ?? [])
            .compactMap { url in
                guard let values = try? url.resourceValues(forKeys: Set(keys)), values.isPackage != true || values.isDirectory != true,
                      values.isSymbolicLink != true else { return nil }
                return (url.standardizedFileURL, values.isDirectory == true)
            }
            .sorted { $0.0.path < $1.0.path }
    }

    // MARK: Identification

    /// install.txt decides when it is usable, then descript.txt, then the files themselves.
    static func identify(_ directory: URL, name: String, source: String, isUnpacked: Bool) -> FoundContent? {
        func has(_ path: String) -> Bool { FileManager.default.fileExists(atPath: directory.appending(path: path).path) }
        func read(_ path: String) -> [String: String] { (try? DescriptParser().parse(contentsOf: directory.appending(path: path))) ?? [:] }
        let install = read("install.txt")
        let hasMaster = has("ghost/master")
        let descript = read(hasMaster ? "ghost/master/descript.txt" : "descript.txt")
        let declared = install["type"].flatMap(ContentType.init(declared:))
        // A package only wraps other content, each with its own install.txt.
        if declared == .package { return nil }

        let type: ContentType
        // Add-ons repeat the folders of the ghost they go into.
        if hasMaster, declared != .supplement { type = .ghost }
        else if let declared { type = declared }
        else if let described = descript["type"].flatMap(ContentType.init(declared:)), described != .package, described != .ghost { type = described }
        else if has("balloons0.png") || has("balloonk0.png") { type = .balloon }
        else if has("surfaces.txt") || (has("descript.txt") && (has("surface0.png") || has("surface0000.png"))) { type = .shell }
        else { return nil }

        var problem: String?
        if type == .ghost {
            if !hasMaster { problem = "Made for an older kind of ghost software that Utatane can’t run." }
            else if (try? GhostPackageLoader().loadGhost(at: directory)) == nil { problem = has("shell") ? "Files are missing, so Utatane can’t load it."
                    : "Has no shell. It’s probably an update for a ghost, not a complete one." }
        } else if type == .balloon, !loadsAsBalloon(directory) {
            problem = "Utatane can’t load it: descript.txt is missing or doesn’t say it’s a balloon."
        }

        // Bundled balloons are installed next to the ghost. Ignore ones that are not really there.
        var metadata = install
        var bundled: [String] = []
        for key in install.keys.sorted() where key.hasPrefix("balloon") && key.hasSuffix(".directory") && !key.hasSuffix(".source.directory") {
            let prefix = String(key.dropLast(".directory".count))
            let folder = (install["\(prefix).source.directory"] ?? install[key] ?? "").replacingOccurrences(of: "\\", with: "/")
            if !folder.isEmpty, !folder.contains(".."), loadsAsBalloon(directory.appending(path: folder)) {
                bundled.append((read("\(folder)/descript.txt")["name"] ?? folder).trimmingCharacters(in: .whitespaces))
            } else { metadata = metadata.filter { !$0.key.hasPrefix(prefix + ".") } }
        }
        return FoundContent(
            type: type,
            name: [descript["name"], install["name"]].compactMap { $0 }.first { !$0.isEmpty } ?? name,
            directory: directory, source: source, isUnpacked: isUnpacked,
            folderName: folderName(install["directory"]) ?? folderName(name) ?? "content",
            intendedGhost: [install["accept"], descript["accept"]].compactMap { $0 }.first { !$0.isEmpty },
            bundledBalloons: bundled, problem: problem, metadata: metadata
        )
    }

    /// Some ghosts carry a balloon with its own install.txt that the ghost never mentions; Utatane would leave it unused.
    private static func undeclaredBalloons(in ghost: FoundContent) -> [FoundContent] {
        let declared = Set(ghost.metadata.filter { $0.key.hasSuffix(".directory") }.map { $0.value.lowercased() })
        return children(of: ghost.directory).filter(\.isDirectory).compactMap { child in
            guard !declared.contains(child.url.lastPathComponent.lowercased()),
                  let found = identify(child.url, name: child.url.lastPathComponent, source: "\(ghost.source) › \(child.url.lastPathComponent)", isUnpacked: false),
                  found.type == .balloon, found.problem == nil else { return nil }
            return found
        }
    }

    private static func loadsAsBalloon(_ directory: URL) -> Bool { (try? BalloonLoader().load(from: directory)) != nil }

    static func folderName(_ raw: String?) -> String? {
        guard let raw else { return nil }
        let cleaned = raw.foldingLegacyTilde.trimmingCharacters(in: CharacterSet(charactersIn: "/\\").union(.whitespacesAndNewlines))
            .components(separatedBy: CharacterSet(charactersIn: "/\\:*?\"<>|\0").union(.newlines)).joined(separator: "_")
        return cleaned.isEmpty || cleaned.hasPrefix(".") ? nil : cleaned
    }
}

public extension ContentType {
    init?(declared raw: String) {
        let value = raw.trimmingCharacters(in: .whitespaces).lowercased().replacingOccurrences(of: ".", with: " ")
        self.init(rawValue: value == "calendar" ? "calendar skin" : value)
    }

    var label: String {
        switch self {
        case .ghost: "Ghost"
        case .shell: "Shell"
        case .balloon: "Balloon"
        case .supplement: "Ghost Add-on"
        case .headline: "Headline"
        case .plugin: "Plugin"
        case .calendarSkin: "Calendar Skin"
        case .calendarPlugin: "Calendar Plugin"
        case .package: "Package"
        }
    }

    var order: Int {
        switch self {
        case .ghost: 0
        case .shell: 1
        case .balloon: 2
        case .supplement: 3
        default: 4
        }
    }

    /// Installed into a ghost rather than next to it.
    var needsGhost: Bool { self == .shell || self == .supplement }
}
