import Foundation
import GhostLibraryCore

/// One trip through the Add window: look inside what the user picked, let them choose, then install.
@MainActor
final class ImportModel: ObservableObject, Identifiable {
    enum Phase { case scanning, review, installing, finished }

    struct Problem: Identifiable {
        let id = UUID()
        let name: String
        let reason: String
    }

    @Published private(set) var phase = Phase.scanning
    @Published private(set) var progress = ""
    @Published private(set) var items: [FoundContent] = []
    @Published private(set) var states: [URL: InstallState] = [:]
    @Published private(set) var targets: [GhostTarget] = []
    @Published private(set) var problems: [Problem] = []
    @Published private(set) var added: [FoundContent] = []
    @Published private(set) var selected: Set<URL> = []
    /// Use unpacked ghosts and balloons from the folder they are in.
    @Published var links = true { didSet { refresh() } }
    /// The shell or add-on whose ghost is being picked.
    @Published var choosing: FoundContent.ID? { didSet { ghostSearch = "" } }
    @Published var ghostSearch = ""
    private var chosenTargets: [URL: URL] = [:]
    private var resolved: [URL: GhostTarget] = [:]
    /// Ghosts that all fit the name a shell or add-on gives.
    private(set) var candidates: [URL: [GhostTarget]] = [:]
    /// How many of a ghost's own files each add-on would replace, by add-on and ghost.
    private var replacements: [[URL]: Int] = [:]

    let previews: PreviewStore
    private(set) var ghosts: [URL: LibraryGhost] = [:]
    private let library: Library
    private let runningGhosts: Set<String>
    private let installer: ContentInstaller
    private let scanner = ContentScanner()
    private var task: Task<Void, Never>?

    init(urls: [URL], library: Library, runningGhosts: Set<String>, preferences: UtatanePreferences, renderer: URL) {
        self.library = library
        self.runningGhosts = runningGhosts
        installer = ContentInstaller(preferences: preferences)
        previews = PreviewStore(renderer: renderer, cacheDirectory: scanner.workDirectory.appending(path: "previews", directoryHint: .isDirectory))
        task = Task { await scan(urls) }
    }

    /// Call when the window closes.
    func close() {
        let running = task
        running?.cancel()
        Task { [scanner] in
            await running?.value
            scanner.cleanUp()
        }
    }

    private func scan(_ urls: [URL]) async {
        let scanner = scanner
        let result = await scanner.scan(urls) { count, name in
            Task { @MainActor [weak self] in self?.progress = "\(name)\n\(count) checked" }
        }
        guard !Task.isCancelled else { return }
        ghosts = await Task.detached {
            Dictionary(uniqueKeysWithValues: result.items.filter { $0.type == .ghost && $0.problem == nil }
                .compactMap { item in Library.ghost(at: item.directory).map { (item.id, $0) } })
        }.value
        items = result.items
        problems = result.failures.map { Problem(name: $0.source, reason: $0.reason) }
        // Plugins and the like run code of their own, so those are left for the user to tick.
        selected = Set(items.filter { [.ghost, .shell, .balloon, .supplement].contains($0.type) }.map(\.id))
        refresh()
        // Replacing a ghost's own files should be a deliberate choice.
        selected.subtract(items.filter { replacedFileCount($0) > 0 }.map(\.id))
        phase = .review
    }

    private func refresh() {
        let own = installer.states(of: items, linking: links, library: library)
        targets = library.ghosts.map { GhostTarget($0) } + items.compactMap { item in
            guard item.type == .ghost, own[item.id] == .ready, selected.contains(item.id), let ghost = ghosts[item.id] else { return nil }
            return GhostTarget(ghost, directory: installer.destination(of: item, linking: links))
        }
        let index = GhostIndex(targets)
        let byID = Dictionary(targets.map { ($0.id, $0) }, uniquingKeysWith: { first, _ in first })
        resolved = [:]
        candidates = [:]
        for item in items where item.type.needsGhost {
            if let target = chosenTargets[item.id].flatMap({ byID[$0] }) { resolved[item.id] = target; continue }
            switch index.match(for: item) {
            case let .one(target): resolved[item.id] = target
            case let .several(targets): candidates[item.id] = targets
            case .none: break
            }
        }
        states = installer.states(of: items, targets: resolved, linking: links, library: library)
    }

    func target(for item: FoundContent) -> GhostTarget? { resolved[item.id] }

    func replacedFileCount(_ item: FoundContent) -> Int {
        guard item.type == .supplement, let target = resolved[item.id] else { return 0 }
        if let known = replacements[[item.id, target.id]] { return known }
        let count = installer.replacedFiles(by: item, in: target).count
        replacements[[item.id, target.id]] = count
        return count
    }

    /// What the ghost picker lists: likely ones first, then everything that fits the search.
    func choices(for item: FoundContent) -> [GhostTarget] {
        let query = ghostSearch.trimmingCharacters(in: .whitespaces)
        guard query.isEmpty else {
            return targets.filter { [$0.name, $0.mainCharacter ?? "", $0.directory.lastPathComponent].contains { $0.localizedCaseInsensitiveContains(query) } }
        }
        let likely = candidates[item.id] ?? []
        return likely + targets.filter { !likely.contains($0) }
    }

    func choose(target: URL, for item: FoundContent) {
        choosing = nil
        chosenTargets[item.id] = target
        selected.insert(item.id)
        refresh()
    }

    func isReady(_ item: FoundContent) -> Bool { states[item.id] == .ready }
    func isSelected(_ item: FoundContent) -> Bool { isReady(item) && selected.contains(item.id) }

    func select(_ items: [FoundContent], _ isOn: Bool) {
        if isOn { selected.formUnion(items.map(\.id)) } else { selected.subtract(items.map(\.id)) }
        refresh()
    }

    var chosen: [FoundContent] { items.filter(isSelected) }
    var canLink: Bool { items.contains { $0.canBeLinked && $0.problem == nil } }

    /// Returns the folders Utatane has to load before they can be used.
    func install() async -> [URL] {
        // Ghosts come first in the list, so shells and add-ons find theirs in place.
        let batch = chosen
        let targets = resolved
        phase = .installing
        problems = []
        var folders: [URL] = []
        for (index, item) in batch.enumerated() {
            progress = "\(item.name)\n\(index + 1) of \(batch.count)"
            let target = item.type.needsGhost ? targets[item.id] : nil
            if item.type == .supplement, let target, runningGhosts.contains(target.directory.lastPathComponent) {
                problems.append(Problem(name: item.name, reason: "\(target.name) is running. Switch to another ghost, then add this again."))
                continue
            }
            do {
                folders += try await Task.detached { [installer, links] in try installer.install(item, target: target, linking: links) }.value
                added.append(item)
            } catch {
                problems.append(Problem(name: item.name, reason: error.localizedDescription))
            }
        }
        phase = .finished
        return folders
    }
}
