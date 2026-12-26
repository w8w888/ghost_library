import Foundation
import UtataneContent

public enum InstallState: Sendable, Equatable {
    case ready
    case needsGhost
    case unusable(String)
    case alreadyInstalled
    /// Another item in the same batch installs to the same place.
    case duplicate(String)
    /// Different content that wants the same folder name; Utatane can only have one of them.
    case folderTaken(by: String)
}

/// A ghost that shells and add-ons can go into; it may still be waiting to be installed itself.
public struct GhostTarget: Identifiable, Sendable, Hashable {
    public let name: String
    /// The main character, which is what a shell's "accept" refers to.
    public let mainCharacter: String?
    public let directory: URL
    public var id: URL { directory }

    public init(_ ghost: LibraryGhost, directory: URL? = nil) {
        name = ghost.name
        mainCharacter = ghost.characters.first { $0.scope == 0 }?.name
        self.directory = directory ?? ghost.directory
    }
}

/// Finds the ghost a shell or add-on names. Built once, because a library can have hundreds of both.
public struct GhostIndex: Sendable {
    public enum Match: Sendable, Equatable {
        case none
        case one(GhostTarget)
        /// Characters such as さくら appear in many ghosts, so only the user can tell.
        case several([GhostTarget])
    }

    private var byCharacter: [String: [GhostTarget]] = [:]
    private var byName: [String: [GhostTarget]] = [:]

    public init(_ targets: [GhostTarget]) {
        for target in targets {
            byName[target.name.foldedForMatching, default: []].append(target)
            if let character = target.mainCharacter { byCharacter[character.foldedForMatching, default: []].append(target) }
        }
    }

    public func match(for content: FoundContent) -> Match {
        guard let key = content.intendedGhost?.foldedForMatching else { return .none }
        let named = byName[key] ?? []
        let candidates = byCharacter[key] ?? named
        if candidates.count == 1 { return .one(candidates[0]) }
        // The ghost named after its character, rather than another one starring the same character.
        let exact = candidates.filter(named.contains)
        if exact.count == 1 { return .one(exact[0]) }
        return candidates.isEmpty ? .none : .several(candidates)
    }
}

/// Copies scanned content to where Utatane's own installer would put it, or adds the user's folder to Utatane's list.
public struct ContentInstaller: Sendable {
    private let preferences: UtatanePreferences
    private let roots: NarInstallationRoots

    public init(preferences: UtatanePreferences) {
        self.preferences = preferences
        let support = preferences.supportDirectory
        roots = NarInstallationRoots(
            ghostsDirectory: support.appending(path: "Ghosts", directoryHint: .isDirectory),
            balloonsDirectory: support.appending(path: "Balloons", directoryHint: .isDirectory)
        )
    }

    /// Where the content ends up. `linking` leaves unpacked ghosts and balloons where they are.
    public func destination(of content: FoundContent, target: GhostTarget? = nil, linking: Bool) -> URL? {
        if linking, content.canBeLinked { return content.directory }
        let parent: URL? = switch content.type {
        case .ghost: roots.ghostsDirectory
        case .balloon: roots.balloonsDirectory
        case .shell: target?.directory.appending(path: "shell", directoryHint: .isDirectory)
        case .supplement: target?.directory
        case .headline: roots.headlinesDirectory
        case .plugin: roots.pluginsDirectory
        case .calendarSkin: roots.calendarSkinsDirectory
        case .calendarPlugin: roots.calendarPluginsDirectory
        case .package: nil
        }
        return content.type == .supplement ? parent : parent?.appending(path: content.folderName, directoryHint: .isDirectory)
    }

    /// States for a whole batch, in order: the first of several identical items wins.
    public func states(of contents: [FoundContent], targets: [URL: GhostTarget] = [:], linking: Bool = false,
                       library: Library) -> [URL: InstallState] {
        var states: [URL: InstallState] = [:]
        var claimed: [String: (name: String, source: String)] = [:]
        // Utatane tells ghosts and balloons apart by folder name, whichever folder they are in.
        var installed: [ContentType: [String: String]] = [:]
        installed[.ghost] = Dictionary(library.ghosts.map { ($0.id.foldedForMatching, $0.name) }, uniquingKeysWith: { first, _ in first })
        installed[.balloon] = Dictionary(library.balloons.map { ($0.id.foldedForMatching, $0.name) }, uniquingKeysWith: { first, _ in first })

        for content in contents {
            states[content.id] = {
                if let problem = content.problem { return .unusable(problem) }
                guard let destination = destination(of: content, target: targets[content.id], linking: linking) else { return .needsGhost }
                if content.type == .supplement { return .ready }
                let name = destination.lastPathComponent.foldedForMatching
                // A linked folder may be a copy of something installed under the name its author gave it.
                if let existing = installed[content.type]?[name] ?? installed[content.type]?[content.folderName.foldedForMatching] {
                    return existing.foldedForMatching == content.name.foldedForMatching ? .alreadyInstalled : .folderTaken(by: existing)
                }
                if destination != content.directory, FileManager.default.fileExists(atPath: destination.path),
                   !Self.isPlaceholder(destination, for: content) { return .alreadyInstalled }
                let place = [.ghost, .balloon].contains(content.type) ? name : destination.path.lowercased()
                let key = "\(content.type.rawValue)/\(place)"
                if let other = claimed[key] {
                    return other.name.foldedForMatching == content.name.foldedForMatching ? .duplicate(other.source) : .folderTaken(by: other.name)
                }
                claimed[key] = (content.name, content.source)
                return .ready
            }()
        }
        return states
    }

    /// Some ghosts ship an outfit's folder with only a few files, for a separate download to fill in.
    private static func isPlaceholder(_ folder: URL, for content: FoundContent) -> Bool {
        func isComplete(_ url: URL) -> Bool { FileManager.default.fileExists(atPath: url.appending(path: "descript.txt").path) }
        return content.type == .shell && isComplete(content.directory) && !isComplete(folder)
    }

    /// The ghost's own files that an add-on would replace with different ones.
    public func replacedFiles(by content: FoundContent, in target: GhostTarget) -> [String] {
        guard content.type == .supplement else { return [] }
        let manager = FileManager.default
        return ((try? manager.subpathsOfDirectory(atPath: content.directory.path)) ?? []).filter { path in
            let new = content.directory.appending(path: path).path, old = target.directory.appending(path: path).path
            var isDirectory: ObjCBool = false
            return !["install.txt", "readme.txt"].contains(path.lowercased()) && manager.fileExists(atPath: old, isDirectory: &isDirectory)
                && !isDirectory.boolValue && !manager.contentsEqual(atPath: new, andPath: old)
        }
    }

    /// Returns the folders Utatane has to load before the content can be used.
    @discardableResult
    public func install(_ content: FoundContent, target: GhostTarget? = nil, linking: Bool = false) throws -> [URL] {
        guard linking, content.canBeLinked else { return try copy(content, target: target) }
        let kind: UtatanePreferences.ContentKind = content.type == .ghost ? .ghost : .balloon
        let folder = ContentLocation(kind: kind, directory: content.directory.deletingLastPathComponent())
        // Utatane does not look for balloons inside a ghost, so those still need a copy.
        var added = try preferences.add([folder]).map(\.directory) + [content.directory]
        for balloon in bundledBalloons(of: content) { added += try copy(balloon, target: nil) }
        return added
    }

    private func bundledBalloons(of ghost: FoundContent) -> [FoundContent] {
        ghost.bundledBalloonFolders.compactMap { source, folder in
            guard let name = ContentScanner.folderName(folder),
                  !FileManager.default.fileExists(atPath: roots.balloonsDirectory.appending(path: name).path) else { return nil }
            let directory = ghost.directory.appending(path: source, directoryHint: .isDirectory)
            return FoundContent(type: .balloon, name: name, directory: directory, source: ghost.source, isUnpacked: false, folderName: name,
                                intendedGhost: nil, bundledBalloons: [], problem: nil, metadata: [:])
        }
    }

    /// Built in a hidden folder first and then moved into place, so a failure leaves nothing half-installed.
    private func copy(_ content: FoundContent, target: GhostTarget?) throws -> [URL] {
        let manager = FileManager.default
        guard let destination = destination(of: content, target: target, linking: false) else { throw InstallFailure.missingGhost }
        if content.type.needsGhost {
            guard let target, manager.fileExists(atPath: target.directory.path) else { throw InstallFailure.missingGhost }
        }
        let parent = destination.deletingLastPathComponent()
        try manager.createDirectory(at: parent, withIntermediateDirectories: true)
        let staging = parent.appending(path: ".ghost-library-\(UUID().uuidString)", directoryHint: .isDirectory)
        defer { try? manager.removeItem(at: staging) }

        if content.type == .supplement {
            try manager.copyItem(at: destination, to: staging)
            try merge(content.directory, into: staging, replacing: true)
            _ = try manager.replaceItemAt(destination, withItemAt: staging)
            return []
        }
        if manager.fileExists(atPath: destination.path) {
            guard Self.isPlaceholder(destination, for: content) else { throw InstallFailure.alreadyExists }
            try manager.copyItem(at: destination, to: staging)
            try merge(content.directory, into: staging, replacing: false)
            _ = try manager.replaceItemAt(destination, withItemAt: staging)
            return [destination]
        }
        try manager.copyItem(at: content.directory, to: staging)
        // A read-only folder of the user's own would stay read-only in the copy.
        ArchiveReader.makeWritable(staging)
        try manager.moveItem(at: staging, to: destination)
        var added = [destination]
        for balloon in bundledBalloons(of: content) { added += try copy(balloon, target: nil) }
        return added
    }

    /// Utatane only knows about balloons that install.txt mentions. Unless there already is a choice,
    /// have it remember the one that came with the ghost, so it is also used when started from Utatane's own menu.
    public func rememberPackagedBalloons(for ghosts: [LibraryGhost], in library: Library) {
        for ghost in ghosts where preferences.balloonDirectoryName(forGhostAt: ghost.directory) == nil {
            guard let standard = library.defaultBalloon(for: ghost), standard.reason == .ghost,
                  Library.packagedBalloons(in: ghost.directory).contains(where: { $0.foldedForMatching == standard.balloon.id.foldedForMatching })
            else { continue }
            preferences.setBalloonDirectoryName(standard.balloon.id, forGhostAt: ghost.directory)
        }
    }

    /// Adds files, leaving everything else in place.
    private func merge(_ source: URL, into destination: URL, replacing: Bool) throws {
        let manager = FileManager.default
        for path in try manager.subpathsOfDirectory(atPath: source.path) where !replacing || path.lowercased() != "install.txt" {
            let from = source.appending(path: path), to = destination.appending(path: path)
            var isDirectory: ObjCBool = false
            guard manager.fileExists(atPath: from.path, isDirectory: &isDirectory) else { continue }
            if isDirectory.boolValue {
                try manager.createDirectory(at: to, withIntermediateDirectories: true)
            } else {
                if manager.fileExists(atPath: to.path) {
                    guard replacing else { continue }
                    try manager.removeItem(at: to)
                }
                try manager.copyItem(at: from, to: to)
            }
        }
    }
}

public enum InstallFailure: LocalizedError {
    case alreadyExists, missingGhost

    public var errorDescription: String? {
        switch self {
        case .alreadyExists: "Something with the same folder name is already installed."
        case .missingGhost: "The ghost it belongs to isn’t installed."
        }
    }
}
