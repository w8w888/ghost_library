import Foundation
import Testing
@testable import GhostLibraryCore

@Suite final class ImportTests {
    let root = FileManager.default.temporaryDirectory.appending(path: "import-\(UUID().uuidString)").standardizedFileURL
    let scanner = ContentScanner()
    deinit {
        try? FileManager.default.removeItem(at: root)
        scanner.cleanUp()
    }

    private var support: URL { root.appending(path: "support") }
    private lazy var preferences = UtatanePreferences(defaults: MemoryDefaults(), supportDirectory: support)

    private func write(_ text: String, _ path: String, _ encoding: String.Encoding = .shiftJIS) throws {
        let url = root.appending(path: path)
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try #require(text.data(using: encoding)).write(to: url)
    }

    private func ghost(_ path: String, name: String, install: String? = nil) throws {
        try write("name,\(name)\nsakura.name,\(name)\nkero.name,none\n", "\(path)/ghost/master/descript.txt")
        try write("type,shell\nname,master\n", "\(path)/shell/master/descript.txt")
        if let install { try write(install, "\(path)/install.txt") }
    }

    private func balloon(_ path: String, name: String, install: String? = nil) throws {
        try write("type,balloon\nname,\(name)\n", "\(path)/descript.txt")
        try write("x", "\(path)/balloons0.png")
        if let install { try write(install, "\(path)/install.txt") }
    }

    private func pack(_ folder: String, _ archive: String, format: String = "zip") throws -> URL {
        let output = root.appending(path: archive)
        let process = Process()
        process.executableURL = URL(filePath: "/usr/bin/bsdtar")
        process.arguments = ["--format", format, "-cf", output.path, "-C", root.appending(path: folder).path, "."]
        try process.run(); process.waitUntilExit()
        try #require(process.terminationStatus == 0)
        return output
    }

    private func target(for content: FoundContent, in targets: [GhostTarget]) -> GhostTarget? {
        if case let .one(target) = GhostIndex(targets).match(for: content) { target } else { nil }
    }

    private func summary(_ result: ScanResult) -> [String] { result.items.map { "\($0.type.label) \($0.name) → \($0.folderName)" } }

    @Test func `tells every kind of content apart`() async throws {
        try ghost("in/g", name: "さくら", install: "type,ghost\nname,x\ndirectory,sakura\n")
        try write("type,shell\nname,着替え\ndirectory,dress\naccept,さくら\n", "in/s/install.txt")
        try balloon("in/b", name: "ふきだし")
        try write("type,supplement\nname,Extra\naccept,さくら\n", "in/x/install.txt")
        try write("type,plugin\nname,P\nid,1\n", "in/p/descript.txt")
        try write("type,headline\nname,H\ndirectory,h\n", "in/h/install.txt")
        try write("type,calendar\nname,C\ndirectory,c\n", "in/c/install.txt")
        try write("surface0\n{\n}\n", "in/old/surfaces.txt")
        try write("type,ghost\nname,Ancient\ndirectory,ancient\n", "in/ancient/install.txt")
        try write("shopping", "in/notes/list.txt")
        let result = await scanner.scan([root.appending(path: "in")])
        #expect(Set(summary(result)) == ["Ghost さくら → sakura", "Shell 着替え → dress", "Balloon ふきだし → b", "Ghost Add-on Extra → x",
                                         "Plugin P → p", "Headline H → h", "Calendar Skin C → c", "Shell old → old", "Ghost Ancient → ancient"])
        let unusable = result.items.filter { $0.problem != nil }.map(\.name)
        #expect(unusable == ["Ancient"])
        let shell = result.items.first { $0.name == "着替え" }
        #expect(shell?.intendedGhost == "さくら")
        let unpacked = result.items.filter(\.isUnpacked)
        #expect(unpacked.count == result.items.count)
        #expect(result.failures.isEmpty)
    }

    @Test(arguments: ["zip", "7zip", "ustar"]) func `opens archives, including ones inside others`(format: String) async throws {
        try ghost("one/deeper", name: "One", install: "type,ghost\nname,One\ndirectory,one\n")
        try balloon("two", name: "Two")
        try FileManager.default.createDirectory(at: root.appending(path: "outer"), withIntermediateDirectories: true)
        let ext = ["zip": "nar", "7zip": "7z", "ustar": "tar"][format]!
        _ = try pack("one", "outer/one.\(ext)", format: format)
        _ = try pack("two", "outer/two.zip")
        try write("not an archive", "outer/broken.nar")
        let result = await scanner.scan([try pack("outer", "collection.zip")])
        #expect(summary(result) == ["Ghost One → one", "Balloon Two → two"])
        #expect(result.items.map(\.source) == ["collection.zip › one.\(ext)", "collection.zip › two.zip"])
        #expect(result.failures.map(\.source) == ["collection.zip › broken.nar"])
    }

    @Test func `ignores unrelated archives in a folder but explains a chosen one`() async throws {
        try write("cv", "misc/resume.txt")
        try FileManager.default.createDirectory(at: root.appending(path: "in"), withIntermediateDirectories: true)
        let archive = try pack("misc", "in/resume.zip")
        let folder = await scanner.scan([root.appending(path: "in")])
        #expect(folder.items.isEmpty && folder.failures.isEmpty)
        #expect(await scanner.scan([archive]).failures.count == 1)
    }

    @Test func `installs content where Utatane expects it`() async throws {
        try ghost("g", name: "さくら", install: "type,ghost\nname,さくら\ndirectory,sakura\nballoon.directory,own\nballoon1.directory,gone\nrefresh,1\n")
        try balloon("g/own", name: "Own")
        try balloon("g/stray", name: "Stray", install: "type,balloon\nname,Stray\ndirectory,stray\naccept,だれか\n")
        try write("日本語", "g/ghost/master/日本語.txt"); try write("英会話", "g/ghost/master/英会話.txt")
        try write("type,shell\nname,着替え\n", "s/descript.txt"); try write("type,shell\nname,着替え\ndirectory,dress\naccept,さくら\n", "s/install.txt")
        try balloon("support/Balloons/own", name: "Already here")
        let found = await scanner.scan([try pack("g", "g.nar"), root.appending(path: "s")]).items
        #expect(found.map(\.name) == ["さくら", "着替え", "Stray"])
        #expect(found[0].bundledBalloons == ["Own"])
        let installer = ContentInstaller(preferences: preferences)
        var library = await Library.load(from: preferences)
        #expect(installer.states(of: found, library: library)[found[1].id] == .needsGhost)
        try installer.install(found[0])
        try installer.install(found[2])
        library = await Library.load(from: preferences)
        #expect(library.ghosts.map(\.id) == ["sakura"])
        // The balloon that was already there is left alone.
        #expect(library.balloons.map(\.name) == ["Already here", "Stray"])
        #expect(FileManager.default.fileExists(atPath: support.appending(path: "Ghosts/sakura/ghost/master/日本語.txt").path))

        let target = try #require(self.target(for: found[1], in: library.ghosts.map { GhostTarget($0) }))
        try installer.install(found[1], target: target)
        #expect(FileManager.default.fileExists(atPath: support.appending(path: "Ghosts/sakura/shell/dress/descript.txt").path))
        #expect(FileManager.default.fileExists(atPath: root.appending(path: "s/install.txt").path))
        let states = installer.states(of: found, targets: [found[1].id: target], library: library)
        #expect(Array(states.values) == Array(repeating: .alreadyInstalled, count: found.count))
    }

    @Test func `the second copy of the same content is a duplicate`() async throws {
        try balloon("a/x", name: "X"); try balloon("b/x", name: "X")
        let found = await scanner.scan([root.appending(path: "a"), root.appending(path: "b")]).items
        let states = ContentInstaller(preferences: preferences).states(of: found, library: Library(ghosts: [], balloons: []))
        let order = found.map { states[$0.id] }
        #expect(order == [.ready, .duplicate("a/x")])
    }

    @Test func `uses unpacked content where it is`() async throws {
        try ghost("mine/Folder A", name: "A", install: "type,ghost\nname,A\ndirectory,a\nballoon.directory,talk\nballoon.source.directory,extra\n")
        try balloon("mine/Folder A/extra", name: "Talk")
        try balloon("mine/Folder B", name: "B")
        let installer = ContentInstaller(preferences: preferences)
        let found = await scanner.scan([root.appending(path: "mine")]).items
        #expect(found.map(\.name) == ["A", "B"])
        for item in found { try installer.install(item, linking: true) }
        let library = await Library.load(from: preferences)
        #expect(library.ghosts.map(\.directory.standardizedFileURL.path) == [root.appending(path: "mine/Folder A").path])
        // The bundled balloon is copied so the ghost's default still works.
        #expect(library.balloons.map(\.id) == ["Folder B", "talk"])
        #expect(library.defaultBalloon(for: library.ghosts[0])?.reason == .ghost)
        #expect(!FileManager.default.fileExists(atPath: support.appending(path: "Ghosts").path))
        let states = installer.states(of: found, linking: true, library: library)
        #expect(Array(states.values) == [.alreadyInstalled, .alreadyInstalled])
    }

    @Test func `a folder already copied into Utatane is not offered again`() async throws {
        try ghost("mine/Folder A", name: "A", install: "type,ghost\nname,A\ndirectory,a\n")
        let installer = ContentInstaller(preferences: preferences)
        let found = await scanner.scan([root.appending(path: "mine")]).items
        try installer.install(found[0], linking: false)
        let library = await Library.load(from: preferences)
        #expect(Array(installer.states(of: found, linking: true, library: library).values) == [.alreadyInstalled])
        #expect(throws: InstallFailure.alreadyExists) { try installer.install(found[0], linking: false) }
    }

    @Test func `a shell can go into a ghost from the same batch`() async throws {
        try ghost("in/g", name: "Host", install: "type,ghost\nname,Host\ndirectory,host\n")
        try write("type,shell\nname,Coat\ndirectory,coat\naccept,host\n", "in/s/install.txt")
        let installer = ContentInstaller(preferences: preferences)
        let found = await scanner.scan([root.appending(path: "in")]).items
        let host = GhostTarget(try #require(Library.ghost(at: found[0].directory)), directory: installer.destination(of: found[0], linking: false))
        let target = try #require(self.target(for: found[1], in: [host]))
        #expect(throws: (any Error).self) { try installer.install(found[1], target: target) }
        try installer.install(found[0])
        try installer.install(found[1], target: target)
        #expect(FileManager.default.fileExists(atPath: support.appending(path: "Ghosts/host/shell/coat/install.txt").path))
    }

    @Test func `an add-on is merged into its ghost`() async throws {
        try ghost("support/Ghosts/host", name: "Host")
        try write("old", "support/Ghosts/host/ghost/master/words.txt")
        try write("type,supplement\nname,More\naccept,Host\n", "in/x/install.txt")
        try write("new", "in/x/ghost/master/words.txt"); try write("extra", "in/x/ghost/master/more/extra.txt")
        let library = await Library.load(from: preferences)
        let found = try #require(await scanner.scan([root.appending(path: "in")]).items.first)
        let target = try #require(self.target(for: found, in: library.ghosts.map { GhostTarget($0) }))
        try ContentInstaller(preferences: preferences).install(found, target: target)
        let host = support.appending(path: "Ghosts/host")
        #expect(try String(contentsOf: host.appending(path: "ghost/master/words.txt"), encoding: .utf8) == "new")
        #expect(FileManager.default.fileExists(atPath: host.appending(path: "ghost/master/more/extra.txt").path))
        #expect(FileManager.default.fileExists(atPath: host.appending(path: "shell/master/descript.txt").path))
        #expect(!FileManager.default.fileExists(atPath: host.appending(path: "install.txt").path))
        #expect(try FileManager.default.contentsOfDirectory(atPath: support.appending(path: "Ghosts").path) == ["host"])
    }

    @Test func `balloons Utatane rejects are flagged and not installed with a ghost`() async throws {
        try ghost("in/g", name: "G", install: "type,ghost\nname,G\ndirectory,g\nballoon.directory,typo\n")
        try write("type,baloon\nname,Typo\n", "in/g/typo/descript.txt")
        try write("type,baloon\nname,Loose\n", "in/loose/descript.txt"); try write("x", "in/loose/balloons0.png")
        let found = await scanner.scan([root.appending(path: "in")]).items
        #expect(found.map(\.name) == ["G", "Loose"])
        #expect(found[0].bundledBalloons.isEmpty)
        #expect(found[1].problem != nil)
    }

    @Test func `matches a tilde however the ghost's text was decoded`() throws {
        #expect(ContentScanner.folderName("a\u{203E}b") == "a~b")
        let balloons = [LibraryBalloon(directory: URL(filePath: "/b/other"), name: "Other"), LibraryBalloon(directory: URL(filePath: "/b/a~b"), name: "Mine")]
        try ghost("t", name: "T", install: "type,ghost\nname,T\nballoon.directory,a~b\n")
        let host = try #require(Library.ghost(at: root.appending(path: "t")))
        #expect(Library(ghosts: [host], balloons: balloons).defaultBalloon(for: host)?.balloon.name == "Mine")
    }

    @Test func `read-only folders in an archive end up writable and can be cleaned up`() async throws {
        try ghost("g", name: "G", install: "type,ghost\nname,G\ndirectory,g\n")
        let master = root.appending(path: "g/ghost/master")
        try FileManager.default.setAttributes([.posixPermissions: 0o555], ofItemAtPath: master.path)
        let archive = try pack("g", "g.nar")
        try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: master.path)
        let own = ContentScanner()
        let found = try #require(await own.scan([archive]).items.first)
        try ContentInstaller(preferences: preferences).install(found)
        try Data().write(to: support.appending(path: "Ghosts/g/ghost/master/saved.txt"))
        // Something left behind by an older version.
        try FileManager.default.setAttributes([.posixPermissions: 0o555], ofItemAtPath: found.directory.appending(path: "ghost/master").path)
        own.cleanUp()
        #expect(!FileManager.default.fileExists(atPath: own.workDirectory.path))
    }

    @Test func `asks when a shell fits several ghosts`() async throws {
        for (folder, name, main) in [("a", "双葉continuance", "双葉"), ("b", "双葉", "双葉"), ("c", "One", "さくら"), ("d", "Two", "さくら")] {
            try write("name,\(name)\nsakura.name,\(main)\nkero.name,うにゅう\n", "support/Ghosts/\(folder)/ghost/master/descript.txt")
            try write("type,shell\n", "support/Ghosts/\(folder)/shell/master/descript.txt")
        }
        for (folder, accept) in [("1", "双葉"), ("2", "さくら"), ("3", "うにゅう")] {
            try write("type,shell\nname,\(folder)\ndirectory,\(folder)\naccept,\(accept)\n", "in/\(folder)/install.txt")
        }
        let index = GhostIndex(await Library.load(from: preferences).ghosts.map { GhostTarget($0) })
        let found = await scanner.scan([root.appending(path: "in")]).items
        guard case let .one(target) = index.match(for: found[0]) else { Issue.record("expected one"); return }
        #expect(target.directory.lastPathComponent == "b")
        guard case let .several(targets) = index.match(for: found[1]) else { Issue.record("expected several"); return }
        #expect(targets.map(\.name).sorted() == ["One", "Two"])
        // The partner's name is shared by hundreds of ghosts and never identifies one.
        #expect(index.match(for: found[2]) == .none)
    }

    @Test func `says when different content wants the same folder`() async throws {
        try ghost("in/1", name: "First", install: "type,ghost\nname,First\ndirectory,same\n")
        try ghost("in/2", name: "Other", install: "type,ghost\nname,Other\ndirectory,same\n")
        let installer = ContentInstaller(preferences: preferences)
        let found = await scanner.scan([root.appending(path: "in")]).items
        let states = installer.states(of: found, library: Library(ghosts: [], balloons: []))
        #expect(states[found[1].id] == .folderTaken(by: "First"))
        try installer.install(found[0])
        let after = installer.states(of: found, library: await Library.load(from: preferences))
        #expect(after[found[0].id] == .alreadyInstalled)
        #expect(after[found[1].id] == .folderTaken(by: "First"))
    }

    @Test func `a packaged balloon is the default even when the ghost does not mention it`() async throws {
        try ghost("in/g", name: "まゆら", install: "type,ghost\nname,まゆら\ndirectory,mayura\n")
        try balloon("in/g/wiz", name: "Black")
        try balloon("support/Balloons/aaa", name: "Aaa")
        try ghost("support/Ghosts/named", name: "Named"); try write("name,Named\nsakura.name,N\nballoon,Black\n", "support/Ghosts/named/ghost/master/descript.txt")
        let installer = ContentInstaller(preferences: preferences)
        for item in await scanner.scan([root.appending(path: "in")]).items { try installer.install(item) }
        let library = await Library.load(from: preferences)
        for ghost in library.ghosts { #expect(library.defaultBalloon(for: ghost) == DefaultBalloon(balloon: library.balloons.first { $0.id == "wiz" }!, reason: .ghost)) }
        installer.rememberPackagedBalloons(for: library.ghosts, in: library)
let remembered = Dictionary(uniqueKeysWithValues: library.ghosts.map { ($0.id, preferences.balloonDirectoryName(forGhostAt: $0.directory)) })
        #expect(remembered == ["mayura": "wiz", "named": nil])
    }

    @Test func `an outfit completes a placeholder folder without replacing anything`() async throws {
        try ghost("support/Ghosts/host", name: "Host"); try write("ghost's own", "support/Ghosts/host/shell/red/surfaces.txt")
        try write("type,shell\nname,Red\n", "in/s/descript.txt"); try write("package", "in/s/surfaces.txt"); try write("art", "in/s/surface0.png")
        try write("type,shell\nname,Red\ndirectory,red\naccept,Host\n", "in/s/install.txt")
        let library = await Library.load(from: preferences), installer = ContentInstaller(preferences: preferences)
        let found = try #require(await scanner.scan([root.appending(path: "in")]).items.first)
        let host = try #require(target(for: found, in: library.ghosts.map { GhostTarget($0) }))
        #expect(installer.states(of: [found], targets: [found.id: host], library: library)[found.id] == .ready)
        try installer.install(found, target: host)
        let red = support.appending(path: "Ghosts/host/shell/red")
        #expect(try String(contentsOf: red.appending(path: "surfaces.txt"), encoding: .utf8) == "ghost's own")
        #expect(FileManager.default.fileExists(atPath: red.appending(path: "surface0.png").path))
        // Complete now, so a second go must not touch it.
        #expect(throws: InstallFailure.alreadyExists) { try installer.install(found, target: host) }
    }

    @Test func `reports what an add-on would replace`() async throws {
        try ghost("support/Ghosts/host", name: "Host"); try write("old", "support/Ghosts/host/ghost/master/words.txt")
        try write("type,supplement\nname,More\naccept,Host\n", "in/x/install.txt")
        try write("new", "in/x/ghost/master/words.txt"); try write("extra", "in/x/ghost/master/extra.txt")
        let library = await Library.load(from: preferences)
        let found = try #require(await scanner.scan([root.appending(path: "in")]).items.first)
        #expect(ContentInstaller(preferences: preferences).replacedFiles(by: found, in: GhostTarget(library.ghosts[0])) == ["ghost/master/words.txt"])
    }

    @Test func `install folder names stay inside the library`() {
        #expect(ContentScanner.folderName("..\\..\\evil") == nil)
        #expect(ContentScanner.folderName("a/b") == "a_b")
        #expect(ContentScanner.folderName("bloody moon\\") == "bloody moon")
        #expect(ContentScanner.folderName(" ") == nil)
    }
}
