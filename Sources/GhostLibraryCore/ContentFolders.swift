import Foundation

/// A folder Utatane reads ghosts or balloons from.
public struct ContentFolder: Identifiable, Sendable, Hashable {
    public let id: String
    public let kind: UtatanePreferences.ContentKind
    public let directory: URL
    public let isBuiltIn: Bool
    public let isEnabled: Bool
}

public struct ContentLocation: Sendable, Hashable {
    public let kind: UtatanePreferences.ContentKind
    public let directory: URL

    public init(kind: UtatanePreferences.ContentKind, directory: URL) {
        self.kind = kind
        self.directory = directory
    }
}

public extension UtatanePreferences {
    private static let sourcesKey = "content.sources"

    /// Raw entries, so fields this plugin does not know survive a rewrite.
    private var storedSources: [[String: Any]] {
        defaults.data(forKey: Self.sourcesKey)
            .flatMap { try? JSONSerialization.jsonObject(with: $0) as? [[String: Any]] } ?? []
    }

    private func store(_ sources: [[String: Any]]) throws {
        try defaults.set(JSONSerialization.data(withJSONObject: sources), forKey: Self.sourcesKey)
    }

    /// In the order Utatane searches them.
    func folders(for kind: ContentKind) -> [ContentFolder] {
        var entries = storedSources.compactMap { entry -> (priority: Int, folder: ContentFolder)? in
            guard entry["kind"] as? String == kind.rawValue, let id = entry["id"] as? String,
                  let directory = (entry["directory"] as? String).flatMap(URL.init(string:)), directory.isFileURL else { return nil }
            return (entry["priority"] as? Int ?? 0, ContentFolder(
                id: id, kind: kind, directory: directory.standardizedFileURL,
                isBuiltIn: entry["isBuiltIn"] as? Bool ?? false, isEnabled: entry["isEnabled"] as? Bool ?? true
            ))
        }
        // Utatane adds its own folder back whenever it is missing.
        if !entries.contains(where: { $0.folder.id == "standard.\(kind.rawValue)" }) {
            let directory = supportDirectory.appending(path: kind == .ghost ? "Ghosts" : "Balloons", directoryHint: .isDirectory)
            entries.append((0, ContentFolder(id: "standard.\(kind.rawValue)", kind: kind, directory: directory.standardizedFileURL,
                                             isBuiltIn: true, isEnabled: true)))
        }
        return entries.sorted { ($0.priority, $0.folder.id) < ($1.priority, $1.folder.id) }.map(\.folder)
    }

    /// Adds folders the way Utatane's own settings do. Returns those that were not there yet.
    @discardableResult
    func add(_ locations: [ContentLocation]) throws -> [ContentLocation] {
        var sources = storedSources
        var added: [ContentLocation] = []
        for location in locations {
            let existing = folders(for: location.kind)
            let path = location.directory.resolvingSymlinksInPath().path
            if let match = existing.first(where: { $0.directory.resolvingSymlinksInPath().path == path }) {
                guard !match.isEnabled, let index = sources.firstIndex(where: { $0["id"] as? String == match.id }) else { continue }
                sources[index]["isEnabled"] = true
            } else {
                let priorities = sources.filter { $0["kind"] as? String == location.kind.rawValue }.compactMap { $0["priority"] as? Int }
                sources.append([
                    "id": UUID().uuidString, "kind": location.kind.rawValue,
                    "name": location.directory.lastPathComponent,
                    "directory": location.directory.standardizedFileURL.absoluteString,
                    "isEnabled": true, "priority": (priorities.max() ?? 0) + 1,
                    "allowsAutomaticSwitching": true, "allowsAutomaticUpdates": true, "isBuiltIn": false
                ])
            }
            added.append(location)
        }
        if !added.isEmpty { try store(sources) }
        return added
    }

    /// Forgets the folder; its files are untouched.
    func remove(_ folder: ContentFolder) throws {
        guard !folder.isBuiltIn else { return }
        try store(storedSources.filter { $0["id"] as? String != folder.id })
    }
}
