import Foundation

public enum LaunchMode: Sendable {
    /// Replace the main ghost.
    case switchTo
    /// Start next to the ghosts already running.
    case call
}

public struct GhostLauncher: Sendable {
    private let bridge: any UtataneBridging
    private let preferences: UtatanePreferences
    private let pollInterval: Duration
    private let startAttempts: Int
    private let ignoredAttempts: Int
    private let balloonAttempts: Int

    public init(
        bridge: any UtataneBridging = UtataneBridge(),
        preferences: UtatanePreferences = UtatanePreferences(),
        pollInterval: Duration = .milliseconds(250),
        startAttempts: Int = 120,
        ignoredAttempts: Int = 32,
        balloonAttempts: Int = 8
    ) {
        self.bridge = bridge
        self.preferences = preferences
        self.pollInterval = pollInterval
        self.startAttempts = startAttempts
        self.ignoredAttempts = ignoredAttempts
        self.balloonAttempts = balloonAttempts
    }

    public func launch(_ ghost: LibraryGhost, balloon: LibraryBalloon, mode: LaunchMode) async throws {
        let before = try await bridge.activeGhosts()
        if let running = before.first(where: { $0.id == ghost.id }) {
            if running.balloon != balloon.name { try await apply(balloon, to: ghost) }
            return
        }
        let command = mode == .switchTo ? "change" : "call"
        let script = try Self.tag(command, "ghost", ghost.id)

        // Set the balloon first so the ghost's greeting already uses it.
        let previous = preferences.balloonDirectoryName(forGhostAt: ghost.directory)
        preferences.setBalloonDirectoryName(balloon.id, forGhostAt: ghost.directory)
        do {
            try await bridge.play(script: script, ghostID: nil)
            try await waitUntilRunning(ghost, replacing: mode == .switchTo ? before.first?.id : nil)
        } catch {
            preferences.setBalloonDirectoryName(previous, forGhostAt: ghost.directory)
            throw error
        }

        // Normally already true; covers a Utatane version that stores the choice differently.
        for _ in 0 ..< balloonAttempts {
            if try await active(ghost)?.balloon == balloon.name { return }
            try await Task.sleep(for: pollInterval)
        }
        try await apply(balloon, to: ghost)
    }

    private func active(_ ghost: LibraryGhost) async throws -> ActiveGhost? {
        try await bridge.activeGhosts().first { $0.id == ghost.id }
    }

    private func apply(_ balloon: LibraryBalloon, to ghost: LibraryGhost) async throws {
        try await bridge.play(script: Self.tag("change", "balloon", balloon.id), ghostID: ghost.id)
    }

    private func waitUntilRunning(_ ghost: LibraryGhost, replacing mainID: String?) async throws {
        for attempt in 0 ..< startAttempts {
            let active = try await bridge.activeGhosts()
            if active.contains(where: { $0.id == ghost.id }) { return }
            // Utatane 0.2.27 stops switching after a NAR is opened from Finder, until it restarts.
            if let mainID, attempt >= ignoredAttempts, active.first?.id == mainID { throw BridgeError.switchIgnored }
            try await Task.sleep(for: pollInterval)
        }
        throw BridgeError.didNotStart(ghost.name)
    }

    static func tag(_ command: String, _ kind: String, _ directoryName: String) throws -> String {
        guard !directoryName.contains(where: { $0.isNewline || $0 == "]" || $0 == "\\" }) else {
            throw BridgeError.invalidName(directoryName)
        }
        let quoted = directoryName.replacingOccurrences(of: "\"", with: "\"\"")
        return "\\![\(command),\(kind),\"\(quoted)\"]\\e"
    }
}
