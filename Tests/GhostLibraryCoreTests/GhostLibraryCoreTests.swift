import Foundation
import Testing
@testable import GhostLibraryCore

private func ghost(_ id: String = "clippy", declares: [String] = []) -> LibraryGhost {
    LibraryGhost(directory: URL(filePath: "/Ghosts/\(id)"), name: id, author: nil,
                 shellDirectory: URL(filePath: "/Ghosts/\(id)/shell/master"), characters: [], declaredBalloons: declares)
}

private func balloon(_ id: String) -> LibraryBalloon {
    LibraryBalloon(directory: URL(filePath: "/Balloons/\(id)"), name: "\(id) name")
}

/// In memory only, so tests leave nothing in ~/Library/Preferences.
final class MemoryDefaults: UserDefaults, @unchecked Sendable {
    private let lock = NSLock()
    private var values: [String: Any] = [:]
    override func object(forKey key: String) -> Any? { lock.withLock { values[key] } }
    override func string(forKey key: String) -> String? { object(forKey: key) as? String }
    override func data(forKey key: String) -> Data? { object(forKey: key) as? Data }
    override func set(_ value: Any?, forKey key: String) { lock.withLock { values[key] = value } }
}

private func scratchPreferences(support: URL = URL(filePath: "/nowhere")) -> UtatanePreferences {
    UtatanePreferences(defaults: MemoryDefaults(), supportDirectory: support)
}

@Suite struct DefaultBalloonTests {
    let balloons = [balloon("aaa"), balloon("mine"), balloon("settings")]

    @Test func `uses the balloon the ghost declares`() {
        let library = Library(ghosts: [], balloons: balloons, fallbackBalloonName: "settings")
        #expect(library.defaultBalloon(for: ghost(declares: ["mine"])) == .init(balloon: balloons[1], reason: .ghost))
        #expect(library.defaultBalloon(for: ghost(declares: ["gone", "MINE"]))?.balloon == balloons[1])
    }

    @Test func `falls back like Utatane when the ghost has none or it is missing`() {
        let library = Library(ghosts: [], balloons: balloons, fallbackBalloonName: "settings")
        #expect(library.defaultBalloon(for: ghost()) == .init(balloon: balloons[2], reason: .unspecified))
        #expect(library.defaultBalloon(for: ghost(declares: ["gone"])) == .init(balloon: balloons[2], reason: .missing("gone")))
        #expect(Library(ghosts: [], balloons: balloons).defaultBalloon(for: ghost())?.balloon == balloons[0])
        #expect(Library(ghosts: [], balloons: []).defaultBalloon(for: ghost()) == nil)
    }

    @Test func `loads ghosts and balloons from disk`() async throws {
        let root = FileManager.default.temporaryDirectory.appending(path: UUID().uuidString)
        defer { try? FileManager.default.removeItem(at: root) }
        func write(_ text: String, _ path: String) throws {
            let url = root.appending(path: path)
            try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
            try #require(text.data(using: .shiftJIS)).write(to: url)
        }
        try write("charset,Shift_JIS\nname,偽・補完さくら\nsakura.name,さくら\nkero.name,うにゅう\ncraftman,Sui\n", "Ghosts/pair/ghost/master/descript.txt")
        try write("type,shell\nname,master\n", "Ghosts/pair/shell/master/descript.txt")
        try write("type,ghost\nballoon.directory,own\n", "Ghosts/pair/install.txt")
        try write("name,Solo\nsakura.name,Solo\nkero.name,none\n", "Ghosts/solo/ghost/master/descript.txt")
        try write("type,shell\nname,master\n", "Ghosts/solo/shell/master/descript.txt")
        try write("type,balloon\nname,Own\nfont.color.r,200\nvalidrect.left,28\n", "Balloons/own/descript.txt")

        let library = await Library.load(from: scratchPreferences(support: root))
        let pair = try #require(library.ghosts.first { $0.id == "pair" })
        #expect(pair.name == "偽・補完さくら")
        #expect(pair.characters.map(\.surfaceID) == [0, 10])
        #expect(library.defaultBalloon(for: pair)?.reason == .ghost)
        #expect(library.ghosts.first { $0.id == "solo" }?.characters.map(\.scope) == [0])
        #expect(library.balloons.first?.style.left == 28)
        #expect(library.balloons.first?.style.red == 200)
    }
}

@Suite struct ContentFolderTests {
    let root = FileManager.default.temporaryDirectory.appending(path: "folders-\(UUID().uuidString)").standardizedFileURL

    private func write(_ text: String, _ path: String) throws {
        let url = root.appending(path: path)
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try Data(text.utf8).write(to: url)
    }

    private func makeGhost(_ path: String, name: String = "G") throws {
        try write("charset,UTF-8\nname,\(name)\n", "\(path)/ghost/master/descript.txt")
        try write("charset,UTF-8\nname,master\n", "\(path)/shell/master/descript.txt")
    }

    @Test func `adds and removes folders without losing Utatane's data`() async throws {
        defer { try? FileManager.default.removeItem(at: root) }
        try makeGhost("support/Ghosts/same", name: "Original"); try makeGhost("else where/same", name: "Copy"); try makeGhost("else where/new", name: "New")
        let preferences = scratchPreferences(support: root.appending(path: "support"))
        let standard = #"[{"id":"standard.ghost","kind":"ghost","name":"Ghost","directory":"\#(root.appending(path: "support/Ghosts/").absoluteString)","isEnabled":true,"priority":0,"allowsAutomaticSwitching":false,"allowsAutomaticUpdates":true,"isBuiltIn":true,"future":"kept"}]"#
        preferences.defaults.set(Data(standard.utf8), forKey: "content.sources")
        let location = ContentLocation(kind: .ghost, directory: root.appending(path: "else where"))
        try preferences.add([location])
        #expect(try preferences.add([location]).isEmpty)

        let stored = try #require(preferences.defaults.data(forKey: "content.sources"))
        let entries = try #require(JSONSerialization.jsonObject(with: stored) as? [[String: Any]])
        #expect(entries[0]["future"] as? String == "kept")
        #expect(entries[0]["allowsAutomaticSwitching"] as? Bool == false)
        // Every field Utatane's decoder requires.
        #expect(Set(entries[1].keys) == ["id", "kind", "name", "directory", "isEnabled", "priority", "allowsAutomaticSwitching", "allowsAutomaticUpdates", "isBuiltIn"])

        let library = await Library.load(from: preferences)
        #expect(library.ghosts.map(\.name) == ["New", "Original"])
        #expect(library.hiddenGhosts.map(\.lastPathComponent) == ["same"])

        try preferences.remove(#require(preferences.folders(for: .ghost).last))
        #expect(await Library.load(from: preferences).ghosts.map(\.name) == ["Original"])
        #expect(FileManager.default.fileExists(atPath: root.appending(path: "else where/new").path))
    }

    @Test func `Utatane's own folder is always included and a missing one is harmless`() async throws {
        defer { try? FileManager.default.removeItem(at: root) }
        try makeGhost("support/Ghosts/a", name: "A")
        let preferences = scratchPreferences(support: root.appending(path: "support"))
        try preferences.add([.init(kind: .ghost, directory: root.appending(path: "unplugged"))])
        #expect(preferences.folders(for: .ghost).map(\.isBuiltIn) == [true, false])
        #expect(await Library.load(from: preferences).ghosts.map(\.name) == ["A"])
    }
}

private actor FakeUtatane: UtataneBridging {
    var active: [ActiveGhost]
    var scripts: [String] = []
    let bootsWith: @Sendable () -> ActiveGhost?

    init(active: [ActiveGhost], bootsWith: @escaping @Sendable () -> ActiveGhost?) {
        self.active = active
        self.bootsWith = bootsWith
    }

    func activeGhosts() -> [ActiveGhost] { active }

    func play(script: String, ghostID: String?) {
        scripts.append("\(ghostID ?? "main") \(script)")
        if script.contains(",ghost,"), let ghost = bootsWith() { active = [ghost] }
    }
}

@Suite struct LauncherTests {
    let preferences = scratchPreferences()

    private func launcher(_ app: FakeUtatane) -> GhostLauncher {
        GhostLauncher(bridge: app, preferences: preferences, pollInterval: .milliseconds(1), startAttempts: 5, ignoredAttempts: 2, balloonAttempts: 2)
    }

    @Test func `the new ghost starts with the chosen balloon`() async throws {
        let preferences = preferences
        let target = ghost()
        let app = FakeUtatane(active: [.init(id: "other", balloon: "x")]) {
            .init(id: "clippy", balloon: "\(preferences.balloonDirectoryName(forGhostAt: target.directory) ?? "") name")
        }
        try await launcher(app).launch(target, balloon: balloon("mine"), mode: .switchTo)
        #expect(await app.scripts == [#"main \![change,ghost,"clippy"]\e"#])
    }

    @Test func `changes the balloon by script if the preference was not used`() async throws {
        let app = FakeUtatane(active: []) { .init(id: "clippy", balloon: "wrong") }
        try await launcher(app).launch(ghost(), balloon: balloon("mine"), mode: .call)
        #expect(await app.scripts == [#"main \![call,ghost,"clippy"]\e"#, #"clippy \![change,balloon,"mine"]\e"#])
    }

    @Test func `a running ghost only changes balloon`() async throws {
        let app = FakeUtatane(active: [.init(id: "clippy", balloon: "aaa name")]) { nil }
        try await launcher(app).launch(ghost(), balloon: balloon("aaa"), mode: .switchTo)
        #expect(await app.scripts.isEmpty)
        try await launcher(app).launch(ghost(), balloon: balloon("mine"), mode: .switchTo)
        #expect(await app.scripts == [#"clippy \![change,balloon,"mine"]\e"#])
    }

    @Test func `a failed start restores the remembered balloon`() async throws {
        preferences.setBalloonDirectoryName("before", forGhostAt: ghost().directory)
        let app = FakeUtatane(active: []) { nil }
        await #expect(throws: BridgeError.didNotStart("clippy")) {
            try await launcher(app).launch(ghost(), balloon: balloon("mine"), mode: .switchTo)
        }
        #expect(preferences.balloonDirectoryName(forGhostAt: ghost().directory) == "before")
    }

    @Test func `reports a switch Utatane ignores`() async throws {
        let app = FakeUtatane(active: [.init(id: "other", balloon: "x")]) { nil }
        await #expect(throws: BridgeError.switchIgnored) {
            try await launcher(app).launch(ghost(), balloon: balloon("mine"), mode: .switchTo)
        }
        #expect(preferences.balloonDirectoryName(forGhostAt: ghost().directory) == nil)
        await #expect(throws: BridgeError.didNotStart("clippy")) {
            try await launcher(app).launch(ghost(), balloon: balloon("mine"), mode: .call)
        }
    }

    @Test func `names cannot inject script or headers`() throws {
        #expect(try GhostLauncher.tag("change", "ghost", #"a,"b""#) == #"\![change,ghost,"a,""b"""]\e"#)
        #expect(throws: BridgeError.self) { try GhostLauncher.tag("change", "ghost", #"x]\![quit"#) }
        #expect(throws: BridgeError.self) { try UtataneBridge.message(command: "SakuraScript", ghostID: "a\r\nCommand: Reload") }
    }
}

@Test func `reads bridge responses`() throws {
    #expect(try UtataneBridge.script(in: "SSTP/1.4 200 OK\r\nCharset: UTF-8\r\nScript: [{\"id\":\"ria\"}]\r\n\r\n") == #"[{"id":"ria"}]"#)
    #expect(try UtataneBridge.script(in: "SSTP/1.4 204 No Content\r\n\r\n").isEmpty)
    #expect(throws: BridgeError.rejected("SSTP/1.4 404 Ghost Not Found")) { try UtataneBridge.script(in: "SSTP/1.4 404 Ghost Not Found\r\n\r\n") }
}

@Test func `selection keys match the ones Utatane writes`() {
    #expect(UtatanePreferences.selectionKey("balloon", ghost: URL(filePath: "/g/ria/", directoryHint: .isDirectory))
        == "dev.utatane.content-selection.L2cvcmlh.balloon")
}
