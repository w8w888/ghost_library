import AppKit
import GhostLibraryCore

struct RestartRequest {
    enum Reason { case switchIgnored, newContent }
    let ghost: LibraryGhost
    let reason: Reason
}

@MainActor
final class LibraryModel: ObservableObject {
    @Published private(set) var library = Library(ghosts: [], balloons: [])
    @Published private(set) var isLoaded = false
    @Published private(set) var active: [ActiveGhost] = []
    @Published private(set) var isUtataneRunning = true
    @Published private(set) var launchingID: String?
    @Published var selectedID: String?
    @Published var search = ""
    @Published var errorMessage: String?
    /// Set when only a restart gets Utatane to start this ghost.
    @Published var restartRequest: RestartRequest?
    @Published private(set) var folders: [ContentFolder] = []
    @Published var showsFolders = false
    @Published var importer: ImportModel? { didSet { if oldValue !== importer { oldValue?.close() } } }
    /// Only explicit choices; every other ghost follows its default.
    @Published private var chosenBalloons: [String: String] = [:]
    @Published private(set) var sort: GhostSort
    @Published var sortsDescending: Bool { didSet { UserDefaults.standard.set(sortsDescending, forKey: "ghostSortDescending") } }
    @Published var showsOnlyFavorites = false
    @Published private(set) var marks: GhostMarks
    /// Measured in the background after each reload, so a ghost may not be here yet.
    @Published private var facts: [String: GhostFacts] = [:]
    private var measuring: Task<Void, Never>?

    let previews: PreviewStore
    private let renderer: URL
    private let preferences = UtatanePreferences()
    private let bridge = UtataneBridge()

    init() {
        let sort = UserDefaults.standard.string(forKey: "ghostSort").flatMap { GhostSort(rawValue: $0) } ?? .name
        self.sort = sort
        sortsDescending = UserDefaults.standard.object(forKey: "ghostSortDescending") as? Bool ?? sort.startsDescending
        marks = UserDefaults.standard.data(forKey: "ghostMarks").flatMap { try? JSONDecoder().decode(GhostMarks.self, from: $0) } ?? GhostMarks()
        renderer = Bundle.main.executableURL!.deletingLastPathComponent().appending(path: "GhostPreviewRenderer")
        Task.detached { ContentScanner.cleanUpAbandoned() }
        previews = PreviewStore(
            renderer: renderer,
            cacheDirectory: FileManager.default.urls(for: .cachesDirectory, in: .userDomainMask)[0]
                .appending(path: "dev.utatane.ghost-library", directoryHint: .isDirectory)
        )
    }

    var visibleGhosts: [LibraryGhost] {
        let query = search.trimmingCharacters(in: .whitespaces)
        let found = library.ghosts.filter { ghost in
            guard !showsOnlyFavorites || marks.isFavorite(ghost.id) else { return false }
            return query.isEmpty || ([ghost.name, ghost.id, ghost.author ?? ""] + ghost.characters.compactMap(\.name))
                .contains { $0.localizedCaseInsensitiveContains(query) }
        }
        return sort.sorted(found, descending: sortsDescending, facts: facts, marks: marks)
    }

    // MARK: Sorting and favorites

    /// Each way to sort starts in its usual direction.
    func choose(_ sort: GhostSort) {
        self.sort = sort
        sortsDescending = sort.startsDescending
        UserDefaults.standard.set(sort.rawValue, forKey: "ghostSort")
    }

    func isFavorite(_ ghost: LibraryGhost) -> Bool { marks.isFavorite(ghost.id) }

    var isSelectionFavorite: Bool { selectedGhost.map { marks.isFavorite($0.id) } ?? false }

    func toggleFavorite(_ ghost: LibraryGhost) {
        marks.toggleFavorite(ghost.id)
        saveMarks()
    }

    func caption(for ghost: LibraryGhost) -> String? {
        if sort.needsFacts, facts[ghost.id] == nil { return "Measuring…" }
        return sort.caption(for: ghost, facts: facts[ghost.id] ?? GhostFacts(), marks: marks)
    }

    func summary(of ghost: LibraryGhost) -> String {
        let known = facts[ghost.id] ?? GhostFacts()
        return [
            GhostSort.day(known.made).map { "Made \($0)" },
            GhostSort.day(known.added).map { "Added \($0)" },
            GhostSort.day(marks.lastUsed[ghost.id]).map { "Last used \($0)" },
            known.size > 0 ? GhostSort.weight(known.size) : nil
        ].compactMap { $0 }.joined(separator: " · ")
    }

    private func saveMarks() {
        if let data = try? JSONEncoder().encode(marks) { UserDefaults.standard.set(data, forKey: "ghostMarks") }
    }

    private func noteOpened(_ ghost: LibraryGhost) {
        marks.opened(ghost.id)
        saveMarks()
    }

    private func measure(_ ghosts: [LibraryGhost]) {
        measuring?.cancel()
        measuring = Task {
            let measured = await Task.detached(priority: .utility) {
                Dictionary(ghosts.map { ($0.id, GhostFacts.measure($0)) }, uniquingKeysWith: { first, _ in first })
            }.value
            if !Task.isCancelled { facts = measured }
        }
    }

    var selectedGhost: LibraryGhost? { library.ghosts.first { $0.id == selectedID } }

    func reload() async {
        let loaded = await Task.detached { [preferences] in await Library.load(from: preferences) }.value
        await previews.invalidate()
        library = loaded
        folders = preferences.folders(for: .ghost) + preferences.folders(for: .balloon)
        await refreshActive()
        if selectedGhost == nil {
            selectedID = active.first.flatMap { running in library.ghosts.first { $0.id == running.id }?.id }
                ?? library.ghosts.first?.id
        }
        isLoaded = true
        measure(loaded.ghosts)
    }

    func refreshActive() async {
        do {
            let current = try await bridge.activeGhosts()
            if current != active { active = current }
            if !isUtataneRunning { isUtataneRunning = true }
            var updated = marks
            var changed = false
            for ghost in current {
                if updated.seen(ghost.id) { changed = true }
            }
            if changed {
                marks = updated
                saveMarks()
            }
        } catch BridgeError.notResponding {
            // Busy or showing a dialog; keep the last known state.
        } catch {
            if !active.isEmpty { active = [] }
            if isUtataneRunning { isUtataneRunning = false }
        }
    }

    func running(_ ghost: LibraryGhost) -> ActiveGhost? { active.first { $0.id == ghost.id } }

    func balloon(for ghost: LibraryGhost) -> LibraryBalloon? {
        library.balloons.first { $0.id == chosenBalloons[ghost.id] } ?? library.defaultBalloon(for: ghost)?.balloon
    }

    func choose(balloonID: String, for ghost: LibraryGhost) {
        let isDefault = library.defaultBalloon(for: ghost)?.balloon.id == balloonID
        chosenBalloons[ghost.id] = isDefault ? nil : balloonID
    }

    func launch(_ ghost: LibraryGhost, mode: LaunchMode) async {
        guard launchingID == nil, let balloon = balloon(for: ghost) else { return }
        if needsRestart(for: [ghost.directory, balloon.directory]) {
            restartRequest = RestartRequest(ghost: ghost, reason: .newContent)
            return
        }
        // Applying a balloon to a ghost that is already running doesn't count as opening it.
        let wasRunning = running(ghost) != nil
        launchingID = ghost.id
        defer { launchingID = nil }
        do {
            try await GhostLauncher(bridge: bridge, preferences: preferences).launch(ghost, balloon: balloon, mode: mode)
            if !wasRunning { noteOpened(ghost) }
        }
        catch BridgeError.switchIgnored { restartRequest = RestartRequest(ghost: ghost, reason: .switchIgnored) }
        catch { errorMessage = error.localizedDescription }
        await refreshActive()
    }

    func restartUtatane(with ghost: LibraryGhost) async {
        guard launchingID == nil, let balloon = balloon(for: ghost) else { return }
        launchingID = ghost.id
        defer { launchingID = nil }
        do {
            try await UtataneProcess(bridge: bridge, preferences: preferences).restart(with: ghost, balloon: balloon)
            noteOpened(ghost)
        }
        catch { errorMessage = error.localizedDescription }
        await refreshActive()
    }

    // MARK: Adding

    func addContent() {
        guard isLoaded, importer == nil else { return }
        let panel = NSOpenPanel()
        panel.canChooseDirectories = true
        panel.canChooseFiles = true
        panel.allowsMultipleSelection = true
        panel.message = "Choose ghosts, shells, balloons or collections: NAR, ZIP and other archives, or folders."
        panel.prompt = "Choose"
        if panel.runModal() == .OK { startImport(panel.urls) }
    }

    @discardableResult
    func startImport(_ urls: [URL]) -> Bool {
        let files = urls.filter(\.isFileURL)
        guard isLoaded, importer == nil, !files.isEmpty else { return false }
        importer = ImportModel(urls: files, library: library, runningGhosts: Set(active.map(\.id)), preferences: preferences, renderer: renderer)
        return true
    }

    func finishImport(_ importer: ImportModel) async {
        let linked = importer.links
        let now = Date()
        for url in await importer.install() { addedDates[url.standardizedFileURL.path] = now }
        await reload()
        let newGhosts = Set(importer.added.filter { $0.type == .ghost }.map { linked && $0.canBeLinked ? $0.directory.lastPathComponent : $0.folderName })
        ContentInstaller(preferences: preferences).rememberPackagedBalloons(for: library.ghosts.filter { newGhosts.contains($0.id) }, in: library)
        // Show the first new ghost.
        if let ghost = importer.added.first(where: { $0.type == .ghost }) {
            let id = linked && ghost.canBeLinked ? ghost.directory.lastPathComponent : ghost.folderName
            if library.ghosts.contains(where: { $0.id == id }) { selectedID = id }
        }
    }

    // MARK: Folders

    func remove(_ folder: ContentFolder) async {
        do { try preferences.remove(folder) } catch { errorMessage = error.localizedDescription }
        await reload()
    }

    func summary(of folder: ContentFolder) -> String {
        guard folder.isEnabled else { return "Turned off in Utatane’s settings" }
        guard FileManager.default.isReadableFile(atPath: folder.directory.path) else { return "Not available" }
        let contents = folder.kind == .ghost ? library.ghosts.map(\.directory) : library.balloons.map(\.directory)
        let count = contents.filter { Self.contains($0, in: folder.directory) }.count
        let noun = folder.kind == .ghost ? "ghost" : "balloon"
        let hidden = folder.kind == .ghost ? library.hiddenGhosts.filter { Self.contains($0, in: folder.directory) }.count : 0
        return "\(count) \(noun)\(count == 1 ? "" : "s")" + (hidden > 0 ? ", \(hidden) skipped (same folder name as another ghost)" : "")
    }

    private static func contains(_ content: URL, in folder: URL) -> Bool {
        content.deletingLastPathComponent().standardizedFileURL.path == folder.standardizedFileURL.path
    }

    /// Utatane reads its folders once, at launch.
    private func needsRestart(for contents: [URL]) -> Bool {
        guard let launched = UtataneProcess.launchDate else { return false }
        return contents.contains { content in
            [content, content.deletingLastPathComponent()].contains { url in
                addedDates[url.standardizedFileURL.path].map { $0 > launched } ?? false
            }
        }
    }

    private var addedDates: [String: Date] {
        get { UserDefaults.standard.dictionary(forKey: "contentAddedDates") as? [String: Date] ?? [:] }
        set { UserDefaults.standard.set(newValue, forKey: "contentAddedDates") }
    }

    func openUtatane() {
        guard let url = NSWorkspace.shared.urlForApplication(withBundleIdentifier: UtatanePreferences.bundleIdentifier) else {
            errorMessage = "Utatane couldn’t be found."
            return
        }
        NSWorkspace.shared.openApplication(at: url, configuration: .init())
    }
}
