import Foundation

/// The parts of Utatane's own preferences the library needs. The keys mirror
/// ContentSourceStore and ContentSelectionStore in Utatane 0.2.27.
public struct UtatanePreferences: @unchecked Sendable {
    public static let bundleIdentifier = "dev.utatane.app"
    let defaults: UserDefaults
    let supportDirectory: URL

    public init(
        defaults: UserDefaults = UserDefaults(suiteName: bundleIdentifier) ?? .standard,
        supportDirectory: URL = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0]
            .appending(path: "Utatane", directoryHint: .isDirectory)
    ) {
        self.defaults = defaults
        self.supportDirectory = supportDirectory
    }

    public enum ContentKind: String, Sendable { case ghost, balloon }

    /// Folders Utatane reads, including any added by the user.
    public func directories(for kind: ContentKind) -> [URL] {
        folders(for: kind).filter(\.isEnabled).map(\.directory)
    }

    /// "Default Balloon" from Utatane's settings.
    public var defaultBalloonDirectoryName: String? {
        defaults.string(forKey: "general.defaultBalloonDirectoryName").flatMap { $0.isEmpty ? nil : $0 }
    }

    public func shellDirectoryName(forGhostAt directory: URL) -> String? {
        defaults.string(forKey: Self.selectionKey("shell", ghost: directory))
    }

    public func balloonDirectoryName(forGhostAt directory: URL) -> String? {
        defaults.string(forKey: Self.selectionKey("balloon", ghost: directory))
    }

    /// Same value Utatane stores when a balloon is picked from its own menu.
    public func setBalloonDirectoryName(_ name: String?, forGhostAt directory: URL) {
        defaults.set(name, forKey: Self.selectionKey("balloon", ghost: directory))
    }

    static func selectionKey(_ kind: String, ghost: URL) -> String {
        let path = Data(ghost.standardizedFileURL.path.utf8).base64EncodedString()
        return "dev.utatane.content-selection.\(path).\(kind)"
    }
}
