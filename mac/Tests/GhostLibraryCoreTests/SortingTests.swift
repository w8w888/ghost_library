import Foundation
import Testing
@testable import GhostLibraryCore

private func ghost(_ id: String, name: String? = nil, author: String? = nil) -> LibraryGhost {
    LibraryGhost(directory: URL(filePath: "/Ghosts/\(id)"), name: name ?? id, author: author,
                 shellDirectory: URL(filePath: "/Ghosts/\(id)/shell/master"), characters: [], declaredBalloons: [])
}

private func facts(size: Int64 = 0, made: Date? = nil) -> GhostFacts {
    var facts = GhostFacts()
    facts.size = size
    facts.made = made
    return facts
}

@Suite struct SortingTests {
    let ghosts = [ghost("c", author: "Ann"), ghost("a"), ghost("b", author: "bob")]

    private func order(_ sort: GhostSort, descending: Bool, facts: [String: GhostFacts] = [:], marks: GhostMarks = GhostMarks()) -> [String] {
        sort.sorted(ghosts, descending: descending, facts: facts, marks: marks).map(\.id)
    }

    @Test func `sorts by name and author in both directions`() {
        #expect(order(.name, descending: false) == ["a", "b", "c"])
        #expect(order(.name, descending: true) == ["c", "b", "a"])
        // "a" has no author, so it is last either way.
        #expect(order(.author, descending: false) == ["c", "b", "a"])
        #expect(order(.author, descending: true) == ["b", "c", "a"])
    }

    @Test func `puts unknown values last and keeps equal ones in name order`() {
        let old = Date(timeIntervalSince1970: 1_000_000_000)
        let new = Date(timeIntervalSince1970: 1_500_000_000)
        let known = ["a": facts(size: 5, made: new), "b": facts(size: 9), "c": facts(size: 5, made: old)]
        #expect(order(.size, descending: true, facts: known) == ["b", "a", "c"])
        #expect(order(.size, descending: false, facts: known) == ["a", "c", "b"])
        #expect(order(.made, descending: true, facts: known) == ["a", "c", "b"])
        #expect(order(.made, descending: false, facts: known) == ["c", "a", "b"])
    }

    @Test func `remembers favorites and use`() throws {
        var marks = GhostMarks()
        let start = Date(timeIntervalSince1970: 1_700_000_000)
        marks.toggleFavorite("b")
        marks.opened("c", at: start)
        marks.opened("c", at: start)
        let first = marks.seen("a", at: start.addingTimeInterval(10))
        let soonAfter = marks.seen("a", at: start.addingTimeInterval(20))
        #expect(first)
        #expect(!soonAfter)
        #expect(marks.timesOpened == ["c": 2])
        #expect(order(.favorites, descending: true, marks: marks) == ["b", "a", "c"])
        #expect(order(.lastUsed, descending: true, marks: marks) == ["a", "c", "b"])
        #expect(order(.timesOpened, descending: true, marks: marks) == ["c", "a", "b"])

        let saved = try JSONDecoder().decode(GhostMarks.self, from: JSONEncoder().encode(marks))
        #expect(saved == marks)
        marks.toggleFavorite("b")
        #expect(!marks.isFavorite("b"))
    }

    @Test func `measures a ghost's folder`() throws {
        let root = FileManager.default.temporaryDirectory.appending(path: "facts-\(UUID().uuidString)")
        defer { try? FileManager.default.removeItem(at: root) }
        let made = Date(timeIntervalSince1970: 1_100_000_000)
        func write(_ text: String, _ path: String, date: Date) throws {
            let url = root.appending(path: path)
            try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
            try Data(text.utf8).write(to: url)
            try FileManager.default.setAttributes([.modificationDate: date], ofItemAtPath: url.path)
        }
        try write("12345", "shell/master/surface0000.png", date: made)
        try write("12345", "shell/master/surface10.png", date: made)
        try write("12345", "shell/master/surface0_eyes.png", date: made)
        try write("surface0\n{\n}\r\nsurface5 {\n}\nsurface.alias\n{\n}\n", "shell/master/surfaces.txt", date: made)
        try write("12345", "shell/summer/surface0.png", date: made)
        try write("1234567", "ghost/master/talk.dic", date: made)
        try write("123", "ghost/master/descript.txt", date: made)
        // Saved while running, so it must not change the date.
        try write("1", "ghost/master/profile/save.txt", date: Date())

        let facts = GhostFacts.measure(root, shellName: "master")
        #expect(facts.poses == 3) // 0, 5 and 10
        #expect(facts.outfits == 2)
        #expect(facts.dialogue == 7)
        #expect(facts.made == made)
        #expect(facts.size == 20 + 45 + 7 + 3 + 1)
        #expect(facts.added != nil)
    }
}
