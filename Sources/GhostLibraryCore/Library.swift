import CryptoKit
import Foundation
import UtataneBalloon
import UtataneCore
import UtataneGhostKit

/// Where and how a balloon draws text, in image pixels. Negative edges count from the right or bottom.
public struct BalloonTextStyle: Sendable, Hashable {
    public var left = 14
    public var top = 14
    public var right = -14
    public var bottom = -14
    public var fontName: String?
    public var fontHeight = 12
    public var red = 0
    public var green = 0
    public var blue = 0

    public init() {}
}

public struct LibraryBalloon: Identifiable, Sendable, Hashable {
    public let directory: URL
    public let name: String
    public let style: BalloonTextStyle
    public var id: String { directory.lastPathComponent }

    public init(directory: URL, name: String, style: BalloonTextStyle = .init()) {
        self.directory = directory
        self.name = name
        self.style = style
    }
}

public struct LibraryCharacter: Sendable, Hashable {
    public let scope: Int
    public let name: String?
    public let surfaceID: Int
}

public struct LibraryGhost: Identifiable, Sendable, Hashable {
    public let directory: URL
    public let name: String
    public let author: String?
    public let shellDirectory: URL
    public let characters: [LibraryCharacter]
    /// Balloon folders the ghost itself asks for, most specific first.
    public let declaredBalloons: [String]
    /// Utatane's identifier for a running ghost is its folder name.
    public var id: String { directory.lastPathComponent }

    /// Identifier accepted by Utatane's --ghost-uuid launch option.
    public var launchIdentifier: String {
        SHA256.hash(data: Data(directory.standardizedFileURL.path.utf8)).prefix(16)
            .map { String(format: "%02x", $0) }.joined()
    }
}

extension String {
    /// Shift_JIS stores "~" where the standard has "‾", so either may turn up for the same name.
    var foldingLegacyTilde: String { replacingOccurrences(of: "\u{203E}", with: "~") }
    var foldedForMatching: String { foldingLegacyTilde.lowercased() }
}

public struct DefaultBalloon: Sendable, Equatable {
    public enum Reason: Sendable, Equatable {
        /// The ghost names this balloon and it is installed.
        case ghost
        /// The ghost names no balloon.
        case unspecified
        /// The ghost names a balloon that is not installed.
        case missing(String)
    }

    public let balloon: LibraryBalloon
    public let reason: Reason
}

public struct Library: Sendable {
    public let ghosts: [LibraryGhost]
    public let balloons: [LibraryBalloon]
    /// Ghosts Utatane skips because an earlier folder has one with the same folder name.
    public let hiddenGhosts: [URL]
    private let fallbackBalloonName: String?

    public init(ghosts: [LibraryGhost], balloons: [LibraryBalloon], hiddenGhosts: [URL] = [], fallbackBalloonName: String? = nil) {
        self.ghosts = ghosts
        self.balloons = balloons
        self.hiddenGhosts = hiddenGhosts
        self.fallbackBalloonName = fallbackBalloonName
    }

    public static func load(from preferences: UtatanePreferences) async -> Library {
        // Folder by folder: one that is unplugged or not permitted must not hide the others.
        var installed: [InstalledGhost] = []
        var hidden: [URL] = []
        for directory in preferences.directories(for: .ghost) {
            for ghost in (try? await FileSystemGhostRepository(rootDirectory: directory).installedGhosts()) ?? [] {
                let name = ghost.rootDirectory.lastPathComponent
                if installed.contains(where: { $0.rootDirectory.lastPathComponent == name }) { hidden.append(ghost.rootDirectory) }
                else { installed.append(ghost) }
            }
        }
        let ghosts = installed.map { ghost(from: $0, preferences: preferences) }
        var balloons: [LibraryBalloon] = []
        for directory in preferences.directories(for: .balloon) {
            for balloon in (try? BalloonLoader().loadInstalled(from: directory)) ?? []
                where !balloons.contains(where: { $0.id == balloon.directory.lastPathComponent }) {
                balloons.append(LibraryBalloon(directory: balloon.directory, name: balloon.name, style: style(of: balloon)))
            }
        }
        balloons.sort { $0.name.localizedStandardCompare($1.name) == .orderedAscending }
        return Library(
            ghosts: ghosts.sorted { $0.name.localizedStandardCompare($1.name) == .orderedAscending },
            balloons: balloons,
            hiddenGhosts: hidden,
            fallbackBalloonName: preferences.defaultBalloonDirectoryName
        )
    }

    /// The balloon the ghost declares, then Utatane's own fallback order.
    public func defaultBalloon(for ghost: LibraryGhost) -> DefaultBalloon? {
        for name in ghost.declaredBalloons {
            if let balloon = balloon(named: name) { return DefaultBalloon(balloon: balloon, reason: .ghost) }
        }
        guard let fallback = fallbackBalloonName.flatMap(balloon(named:)) ?? balloons.first else { return nil }
        return DefaultBalloon(balloon: fallback, reason: ghost.declaredBalloons.first.map { .missing($0) } ?? .unspecified)
    }

    private func balloon(named directoryName: String) -> LibraryBalloon? {
        let folded = directoryName.foldedForMatching
        return balloons.first { $0.id == directoryName }
            ?? balloons.first { $0.id.foldedForMatching == folded }
            // Some ghosts give the balloon's display name instead of its folder.
            ?? balloons.first { $0.name.foldedForMatching == folded }
    }

    /// A ghost that is not in the library yet, for previews.
    public static func ghost(at directory: URL) -> LibraryGhost? {
        (try? GhostPackageLoader().loadGhost(at: directory)).map { ghost(from: $0, preferences: UtatanePreferences()) }
    }

    private static func style(of installed: BalloonDefinition) -> BalloonTextStyle {
        // Settings can differ per image; the preview shows the main character's first one.
        let balloon = BalloonLoader().effectiveDefinition(for: installed, speaker: .sakura, style: 0)
        var style = BalloonTextStyle()
        style.left = balloon.originX
        style.top = balloon.originY
        style.right = balloon.wordWrapPointX != 0 ? balloon.wordWrapPointX : balloon.validRectRight ?? style.right
        style.bottom = balloon.validRectBottom ?? style.bottom
        style.fontName = balloon.fontName
        style.fontHeight = balloon.fontHeight
        style.red = balloon.fontColor.red
        style.green = balloon.fontColor.green
        style.blue = balloon.fontColor.blue
        return style
    }

    /// Balloons that came inside the ghost's own package. Authors often included one without mentioning it in install.txt.
    static func packagedBalloons(in ghost: URL) -> [String] {
        let children = (try? FileManager.default.contentsOfDirectory(at: ghost, includingPropertiesForKeys: nil, options: .skipsHiddenFiles)) ?? []
        return children.sorted { $0.path < $1.path }.flatMap { child -> [String] in
            guard !["ghost", "shell"].contains(child.lastPathComponent.lowercased()),
                  FileManager.default.fileExists(atPath: child.appending(path: "descript.txt").path),
                  (try? BalloonLoader().load(from: child)) != nil else { return [] }
            let install = (try? DescriptParser().parse(contentsOf: child.appending(path: "install.txt"))) ?? [:]
            return [ContentScanner.folderName(install["directory"]), child.lastPathComponent].compactMap { $0 }
        }
    }

    private static func ghost(from installed: InstalledGhost, preferences: UtatanePreferences) -> LibraryGhost {
        let parser = DescriptParser()
        let root = installed.rootDirectory
        let descript = (try? parser.parse(contentsOf: root.appending(path: "ghost/master/descript.txt"))) ?? [:]
        let install = (try? parser.parse(contentsOf: root.appending(path: "install.txt"))) ?? [:]
        // Preview the shell Utatane will actually start with.
        let remembered = preferences.shellDirectoryName(forGhostAt: root)
        let shell = installed.shells.first { $0.directory.lastPathComponent == remembered }
        var declared: [String] = []
        for value in [descript["balloon"], descript["default.balloon.path"], install["balloon.directory"]] {
            guard let value else { continue }
            let name = value.replacingOccurrences(of: "\\", with: "/")
                .split(separator: "/").last.map { $0.trimmingCharacters(in: .whitespaces) } ?? ""
            if !name.isEmpty, !declared.contains(name) { declared.append(name) }
        }
        for name in packagedBalloons(in: root) where !declared.contains(name) { declared.append(name) }
        return LibraryGhost(
            directory: root,
            name: installed.name,
            author: [descript["craftmanw"], descript["craftman"]].compactMap { $0 }.first { !$0.isEmpty },
            shellDirectory: shell?.directory ?? installed.defaultShellDirectory,
            characters: installed.characters.filter { character in
                // Single-character ghosts conventionally call the partner "none".
                character.scope != 1 || character.name.map { !["", "none"].contains($0.lowercased()) } ?? false
            }.map { LibraryCharacter(scope: $0.scope, name: $0.name, surfaceID: $0.defaultSurfaceID) },
            declaredBalloons: declared
        )
    }
}
