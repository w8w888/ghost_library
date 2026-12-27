import AppKit

/// Restarts Utatane into a given ghost, for when it no longer switches by itself.
public struct UtataneProcess: Sendable {
    private let bridge: any UtataneBridging
    private let preferences: UtatanePreferences

    public init(bridge: any UtataneBridging = UtataneBridge(), preferences: UtatanePreferences = UtatanePreferences()) {
        self.bridge = bridge
        self.preferences = preferences
    }

    /// nil when Utatane is not running.
    @MainActor
    public static var launchDate: Date? {
        NSRunningApplication.runningApplications(withBundleIdentifier: UtatanePreferences.bundleIdentifier).first?.launchDate
    }

    @MainActor
    public func restart(with ghost: LibraryGhost, balloon: LibraryBalloon) async throws {
        let identifier = UtatanePreferences.bundleIdentifier
        guard let url = NSWorkspace.shared.urlForApplication(withBundleIdentifier: identifier) else { throw BridgeError.notRunning }
        // A normal quit, so the current ghost saves its state.
        for app in NSRunningApplication.runningApplications(withBundleIdentifier: identifier) { app.terminate() }
        try await wait(BridgeError.notResponding) {
            NSRunningApplication.runningApplications(withBundleIdentifier: identifier).isEmpty
        }
        preferences.setBalloonDirectoryName(balloon.id, forGhostAt: ghost.directory)
        let configuration = NSWorkspace.OpenConfiguration()
        configuration.arguments = ["--ghost-uuid", ghost.launchIdentifier]
        _ = try await NSWorkspace.shared.openApplication(at: url, configuration: configuration)
        // Utatane reads every ghost first, which takes about 15 seconds with 900 of them.
        try await wait(BridgeError.didNotStart(ghost.name), seconds: 60) {
            (try? await bridge.activeGhosts())?.contains { $0.id == ghost.id } ?? false
        }
    }

    @MainActor
    private func wait(_ failure: BridgeError, seconds: Int = 20, until condition: @MainActor () async -> Bool) async throws {
        for _ in 0 ..< seconds * 4 {
            if await condition() { return }
            try await Task.sleep(for: .milliseconds(250))
        }
        throw failure
    }
}
